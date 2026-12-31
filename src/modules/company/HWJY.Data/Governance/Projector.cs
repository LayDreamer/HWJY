namespace HWJY.Data;

internal record Work(long Id, string Alias, long Round, long Version, long Mapping, string Subject, string Inputs, string Holder, long Token);
internal record Lease(string Holder, long Token);
internal record Outcome(string Result, bool Visible, bool Repeated);

public sealed class Projector(LocalData data,long? workerEpoch=null)
{
    private const string Key = "projector_id=@p0 AND scope_version_id=@p1 AND projector_version=@p2 AND mapping_version=@p3 AND subject_key=@p4";

    private void AssertOwner(Sql db)
    {
        if(workerEpoch!=null && db.Number("""
             SELECT COUNT(*) FROM pub_worker_lease WHERE resource_key='sandbox'
              AND fencing_token=@p0 AND expires_at>UTC_TIMESTAMP(6)
              AND holder_id=IS_USED_LOCK('hwjy-g103-worker')
            """,workerEpoch)!=1) throw new InvalidOperationException("G1.Fenced");
    }
    internal Work? Claim()
    {
        var allowed=data.Settings.Sources.Select(p=>p.Alias).Where(a=>a!="D01").Distinct().ToArray();
        if(allowed.Length==0) return null;
        return ClaimWhere("BINARY projector_id IN ("+string.Join(",",allowed.Select((_,i)=>"@p"+(i+1)))+")",allowed);
    }

    internal Work? ClaimGovernance(string tenant,string org,string instance,string[] sources)
    {
        if (sources.Length==0 || new[]{tenant,org,instance}.Any(string.IsNullOrWhiteSpace)) return null;
        return ClaimWhere("""
            BINARY projector_id='D01' AND EXISTS (
              SELECT 1 FROM lab_publication p WHERE p.id=int_projection_work.scope_version_id
              AND BINARY p.tenant=@p1 AND BINARY p.org=@p2 AND BINARY p.instance=@p3
              AND p.state='Published' AND p.published_at<=UTC_TIMESTAMP(6)
              AND p.tenant=inputs->>'$.tenant' AND p.org=inputs->>'$.org'
              AND p.source_version=inputs->>'$.version' AND p.digest=inputs->>'$.digest'
              AND BINARY p.source IN (
            """+string.Join(",",sources.Select((_,i)=>"@p"+(i+4)))+"))",[tenant,org,instance,..sources]);
    }

    internal Work? ClaimPublication(Data01.CaptureScope c)=>ClaimWhere("""
        BINARY projector_id='D01' AND inputs->>'$.tenant'=@p1 AND inputs->>'$.org'=@p2
        AND EXISTS(SELECT 1 FROM int_run r JOIN int_source_object o ON o.id=r.source_object_id
         WHERE r.id=int_projection_work.scope_version_id AND r.round_id=r.id AND r.state='Published'
         AND o.enabled=1 AND o.source_instance_id=@p3 AND o.projector_id=@p4 AND r.scope_key=@p5
         AND inputs->>'$.version'=CONCAT('G1-',r.id))
        """,[c.Tenant,c.Org,c.Instance,c.Alias,c.Company.ToString()]);

    private Work? ClaimWhere(string predicate,string[] parameters)
    {
        if(workerEpoch!=null) {using var main=data.Main(); AssertOwner(main);}
        using var ods = data.Ods(true);
        var holder = Guid.NewGuid().ToString("N");
        if (ods.Write($"""
            UPDATE int_projection_work SET state='Running',attempt_no=attempt_no+1,fencing_token=fencing_token+1,
              holder_id=@p0,lease_until=UTC_TIMESTAMP(6)+INTERVAL 60 SECOND
            WHERE (state='Pending' OR (state='Running' AND lease_until<=UTC_TIMESTAMP(6))) AND projector_version=1 AND subject_key='FULL'
              AND ({predicate})
            ORDER BY id LIMIT 1
            """, [holder, ..parameters]) == 0) return null;
        return ods.Read("""
            SELECT id,projector_id,scope_version_id,projector_version,mapping_version,subject_key,inputs,fencing_token
            FROM int_projection_work WHERE holder_id=@p0 AND state='Running'
            """, r => new Work(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3), r.GetInt64(4), r.GetString(5), r.GetString(6), holder, r.GetInt64(7)), holder).Single();
    }

    internal void Confirm(Work work, string state = "Done")
    {
        if(workerEpoch!=null) {using var main=data.Main(); AssertOwner(main);}
        using var ods = data.Ods(true);
        if (ods.Write("""
            UPDATE int_projection_work SET state=@p0,confirmed_at=UTC_TIMESTAMP(6),lease_until=NULL
            WHERE id=@p1 AND holder_id=@p2 AND fencing_token=@p3 AND state='Running' AND lease_until>UTC_TIMESTAMP(6)
            """, state, work.Id, work.Holder, work.Token) != 1) throw new InvalidOperationException("G1.WorkFenced");
    }

    internal Lease Acquire()
    {
        var holder = Guid.NewGuid().ToString("N");
        return data.Transact(db =>
        {
            if (db.Write("""
                UPDATE pub_worker_lease SET holder_id=@p0,fencing_token=fencing_token+1,expires_at=UTC_TIMESTAMP(6)+INTERVAL 30 SECOND
                WHERE resource_key='goods' AND (expires_at IS NULL OR expires_at<=UTC_TIMESTAMP(6))
                """, holder) != 1) throw new InvalidOperationException("G1.Busy");
            return new Lease(holder, db.Number("SELECT fencing_token FROM pub_worker_lease WHERE resource_key='goods'"));
        });
    }

    internal static void Fence(Sql db, Lease lease)
    {
        if (db.Number("""
            SELECT fencing_token FROM pub_worker_lease WHERE resource_key='goods' AND holder_id=@p0 AND
              fencing_token=@p1 AND expires_at>UTC_TIMESTAMP(6) FOR UPDATE
            """, lease.Holder, lease.Token) != lease.Token) throw new InvalidOperationException("G1.MainFenced");
    }

    internal void Release(Lease lease) => data.Transact(db => db.Write("""
        UPDATE pub_worker_lease SET expires_at=NULL,holder_id=NULL
        WHERE resource_key='goods' AND holder_id=@p0 AND fencing_token=@p1 AND expires_at>UTC_TIMESTAMP(6)
        """, lease.Holder, lease.Token));

    internal static long Revision(Sql db) => db.Number("SELECT COALESCE(MAX(id),0) FROM mdm_mapping_revision");

    // Replay the latest complete sets after a mapping revision. A crash between databases is repaired on the next drain.
    internal void Reconcile()
    {
        using var main = data.Main();
        if(!data.Runtime.Local) return;
        var revision = Revision(main);
        using var ods = data.Ods(true);
        foreach (var profile in data.Settings.Sources.Where(x=>!data.Managed(x.Alias)))
        {
            var round = ods.Number("""
                SELECT r.round_id FROM int_run r JOIN int_source_object s ON s.id=r.source_object_id
                WHERE r.id=r.round_id AND s.projector_id=@p0 AND r.state='Published' ORDER BY r.publish_seq DESC LIMIT 1
                """, profile.Alias);
            if (round == 0) continue;
            try
            {
                ods.Write("""
                    INSERT INTO int_projection_work(projector_id,scope_version_id,projector_version,mapping_version,subject_key,inputs)
                    SELECT projector_id,scope_version_id,projector_version,@p0,subject_key,inputs
                    FROM int_projection_work WHERE scope_version_id=@p1 AND projector_id=@p2 AND projector_version=1
                      AND subject_key='FULL' AND NOT EXISTS (SELECT 1 FROM int_projection_work WHERE scope_version_id=@p1
                        AND projector_id=@p2 AND projector_version=1 AND mapping_version=@p0 AND subject_key='FULL')
                    ORDER BY id LIMIT 1
                    """, revision, round, profile.Alias);
            }
            catch (MySqlConnector.MySqlException e) when (e.Number == 1062) { /* competing replay already enqueued */ }
        }
    }

    private static Outcome? Previous(Sql db, Work work) => db.Read("SELECT result_ref,visible FROM std_projection_applied WHERE " + Key,
        r => new Outcome(r.GetString(0), r.GetBoolean(1), true), work.Alias, work.Round, work.Version, work.Mapping, work.Subject).SingleOrDefault();

    internal void VerifyWork(Work work)
    {
        using var ods = data.Ods(true);
        if (ods.Number("SELECT COUNT(*) FROM int_projection_work WHERE " + Key + """
             AND id=@p5 AND holder_id=@p6 AND fencing_token=@p7 AND state='Running'
             AND lease_until>UTC_TIMESTAMP(6) AND inputs=CAST(@p8 AS JSON)
            """, work.Alias, work.Round, work.Version, work.Mapping, work.Subject, work.Id, work.Holder, work.Token, work.Inputs) != 1)
            throw new InvalidOperationException("G1.WorkFenced");
    }

    internal Outcome Apply(Work work)
    {
        VerifyWork(work);
        using (var main = data.Main())
            if (Previous(main, work) is { } applied) return applied;
        var profile=data.Settings.Sources.Single(x=>x.Alias==work.Alias);
        using var spool=Spool(profile,data.Runtime.Budget.SpoolBytes);
        var pub = new PublishedReader(data).Restore(work.Alias, work.Round, work.Inputs, true,
            spool==null ? null : spool.Append);
        spool?.Attach(pub);
        var extended = data.Managed(work.Alias);
        var findings = extended ? SandboxProjection.Inspect(pub) : Quality.Inspect(pub);
        if(extended) data.Runtime.Probe("governing");
        Relationships? graph=null;
        var valid = true;
        if (work.Alias == "activity")
        {
            graph = Relationships.Build(pub, data.Settings.Sources.Single(x => x.Alias == work.Alias).Company.ToString());
            findings.AddRange(graph.Findings);
            valid = graph.Lines.Count > 0 && graph.Findings.Count == 0;
        }
        VerifyWork(work);
        var lease = Acquire();
        try
        {
            VerifyWork(work);
            return data.Transact(db =>
            {
                Fence(db, lease);
                AssertOwner(db);
                if (Previous(db, work) is { } prior) return prior;
                if (extended) db.Number("SELECT version_no FROM int_nd_setting WHERE alias_name=@p0 FOR UPDATE",work.Alias);
                var retired=extended && db.Number("SELECT COUNT(*) FROM int_nd_policy WHERE alias_name=@p0 AND org_id=@p1 AND instance_name=@p2 AND company_id=@p3 AND enabled=1 AND minimum_version<=@p4",
                    work.Alias,data.Settings.Org,profile.Instance,profile.Company,pub.ProfileVersion)!=1;
                var stale = retired || (!extended && Revision(db) != work.Mapping) || db.Number(
                    "SELECT COALESCE(MAX(publish_seq),0) FROM std_projection_applied WHERE projector_id=@p0 AND visible=1", work.Alias) > pub.Sequence;
                if (!stale && valid && data.Extended && work.Alias is "activity" or "product") SampleIndex.Save(db,data.Settings.Org,pub,graph);
                int streamedIssues=0;
                if (!stale && extended)
                {
                    SandboxProjection.Save(db,data.Settings.Org,pub,findings);
                    var writeBlocks=spool is {Count:>0} && SandboxProjection.Materialize(db,data.Settings.Org,pub,spool.Child,spool.ObjectId,spool.Count,spool.Proof);
                    if(spool!=null)
                        foreach(var block in spool.Blocks(pub))
                        {
                            var issues=SandboxProjection.Inspect(block).Where(x=>x.Row.ObjectId==spool.ObjectId).ToList();
                            streamedIssues+=issues.Count;
                            if(writeBlocks) SandboxProjection.Save(db,data.Settings.Org,block with{Tables=new(){[spool.Child]=block.Rows(spool.Child)}},issues,true);
                            foreach(var issue in issues) SaveIssue(db,issue);
                        }
                }
                if (!stale)
                    foreach (var issue in findings)
                        SaveIssue(db,issue);
                var result = stale ? "Superseded" : valid ? $"Rows={(spool?.Count ?? 0)+pub.Tables.Values.Sum(x => x.Count)} Issues={findings.Count+streamedIssues}" : "Quarantined";
                db.Write("""
                    INSERT INTO std_projection_applied(projector_id,scope_version_id,projector_version,mapping_version,subject_key,
                        applied_at,result_ref,inputs,publish_seq,visible)
                    VALUES(@p0,@p1,@p2,@p3,@p4,UTC_TIMESTAMP(6),@p5,@p6,@p7,@p8)
                    """, work.Alias, work.Round, work.Version, work.Mapping, work.Subject, result, work.Inputs, pub.Sequence, !stale && valid);
                Fence(db, lease);
                AssertOwner(db);
                return new Outcome(result, !stale && valid, false);
            });
        }
        finally { Release(lease); }
    }

    internal static ProjectionSpool? Spool(HWJY.Collector.Core.SourceProfile profile,long quota)
    {
        // Only partition rules whose entire dependency set fits in the bounded parent index.
        string? child=profile.Objects switch {
            [{Budget:not null,Name:"Line"}]=>"Line",
            [{Name:"Catgory"},{Name:"Product",Budget:not null}]=>"Product",
            _=>null
        };
        return child==null?null:new ProjectionSpool(child,quota);
    }

    private static void SaveIssue(Sql db,Finding issue)
    {
        var key = $"{issue.Row.Version}/{issue.Row.Id}/{issue.Reason}";
        db.Write("""
            INSERT INTO dq_issue(issue_key,reason_code,detected_scope_version_id,observation_id,source_object_id,details)
            SELECT @p0,@p1,@p2,@p3,@p4,@p5 WHERE NOT EXISTS (SELECT 1 FROM dq_issue WHERE issue_key=@p0)
            """, key, issue.Reason, issue.Row.Version, issue.Row.Id, issue.Row.ObjectId, issue.Details);
    }

    public int Drain()
    {
        Reconcile();
        int processed = 0;
        while (Claim() is { } work)
        {
            var result = Apply(work);
            data.Runtime.Probe("after-main");
            Confirm(work, result.Visible ? "Done" : result.Result);
            Console.WriteLine($"Governed {work.Alias} round={work.Round} mapping={work.Mapping} {result.Result} ackOnly={result.Repeated}");
            processed++;
        }
        return processed;
    }
}
