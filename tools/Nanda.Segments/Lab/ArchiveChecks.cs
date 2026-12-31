using MySqlConnector;
using Nanda.Segments;
using System.Text.Json;

internal static partial class Lab
{
    static Archive Export(MySqlConnection ods, Receipt receipt)
    {
        List<Item> rows = [];
        using var cmd = new MySqlCommand("""
            SELECT i.obj,i.part,i.seq,convert(i.body using utf8mb4)
            FROM ods_item i JOIN ods_run r ON i.run_id=r.run_id
            WHERE r.state='Published' AND i.run_id=@run ORDER BY part,seq,pk
            """, ods);
        cmd.Parameters.AddWithValue("@run", receipt.Run);
        using var r = cmd.ExecuteReader();
        while (r.Read()) rows.Add(new(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetString(3)));
        return new(receipt, rows.ToArray());
    }
    static void ArchiveChecks(MySqlConnection src, MySqlConnection ods, Plan p)
    {
        var runner = Agent();
        var a = Export(ods, runner.Run(5, p, default));
        var b = Export(ods, runner.Run(6, p, default));
        var problem = Handover.Evaluate(new(p, a, b, []));
        Check(problem.StopReceipt == null && problem.Differences.Length == 5 && problem.PendingWinnerIds.Length == 1 &&
            problem.Exceptions.Any(x => x.Kind == "MissingReview") && problem.Exceptions.Any(x => x.Kind == "CodeLink"), "Dispute");
        Console.WriteLine("DISPUTE " + JsonSerializer.Serialize(problem));
        Exec(src, """
            UPDATE CodeRelation SET parent_id=0,code='BOX',acode=NULL,unpack=0 WHERE id=1;
            INSERT INTO CodeRelation(id,code,acode,parent_id,ptask_id,unpack)
              VALUES(3,'B1','S1',1,1,0),(4,'B2','S2',1,1,0),(5,'B3','S3',1,1,0);
            UPDATE SheetDetail SET code='BOX' WHERE company_id=1;
            UPDATE Winner SET `delete`=0 WHERE id=1;
            INSERT INTO Winner(id,company_id,code,prize_id,status) VALUES(2,1,'S2',1,1),(3,1,'S3',1,1);
            INSERT INTO SailsScanLog(id,company_id,code,awardSailsID) VALUES(2,1,'S2',1),(3,1,'S3',1);
            UPDATE wx_mch_pay_log SET code='S2' WHERE id=1;
            UPDATE WriteOffDetail SET winner_id=3 WHERE id=1;
            """);
        var history = Export(ods, runner.Run(30, p, default));
        Exec(src, "UPDATE Winner SET status=2 WHERE id=2");
        var final = Export(ods, runner.Run(31, p, default));
        var input = new Rehearsal(p, history, final, Handover.Required.ToArray());
        var review = Handover.Evaluate(input);
        Console.WriteLine("REVIEW " + JsonSerializer.Serialize(review));
        Check(review.StopReceipt != null && !review.CanIssue && review.Differences.Length == 1 &&
            review.PendingWinnerIds.Length == 3, "Custody");
        var before=Handover.Trace(p,history,"Winner","2");
        var after=Handover.Trace(p,final,"Winner","2");
        Check(before.Observation!=after.Observation && after.Run==long.Parse(review.Final) &&
            Handover.Evaluate(input).StopReceipt==review.StopReceipt,"SealedHistory");
        Reject(()=>Handover.Evaluate(input with {Proofs=[..input.Proofs,input.Proofs[0]]}),"ProofSet");
        Reject(()=>Handover.Trace(p,final,"Winner","unknown"),"MissingObservation");
        Pass("Data02 archive historical correction traced; duplicate stop proof rejected; repeat receipt stable");
        Check(Handover.Evaluate(input with { Proofs = [] }).StopReceipt == null, "Prerequisites");
        Reject(() => Handover.Evaluate(input with { Final = history }), "Lineage");
        Reject(() => Handover.Evaluate(input with { Plan = p with { Revision = 2 } }), "ArchiveDigest");
        var path = Path.Combine(Env("OUTPUT"), "synthetic.json");
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        JsonSerializer.Serialize(output, input);
        Pass("history / final / stop proof / 3 manual candidates / blocked release");
    }
}
