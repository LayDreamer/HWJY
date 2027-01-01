using System.Text;
using System.Text.RegularExpressions;

namespace HWJY.Data.Governance;

public record ProductSource(int id,int company_id,int? catgory_id,string? name,string? pcode,string? time,
    string? spec,string? pack_level,string? pack_rate,string? pure,int? delete,int? is_checked);
public record ProductVerdict(string Code,string Name,string Spec,string Unit,string State,string Flags);
public static class ProductRules
{
    public const string Basis="本地验证授权 V1 · 未删除且已核、名称唯一、编码无冲突、单一容量，按个计数，无包装换算";
    public static ProductVerdict[] Evaluate(ProductSource[] input,int company)
    {
        if(company<=0 || input.Any(x=>x.company_id!=company) || input.DistinctBy(x=>x.id).Count()!=input.Length)
            throw new InvalidDataException("Nd.Scope");
        static string Clean(string? value)=>(value??"").Normalize(NormalizationForm.FormC).Trim();
        var codes=input.ToLookup(x=>Clean(x.pcode),StringComparer.OrdinalIgnoreCase);
        var names=input.ToLookup(x=>Clean(x.name),StringComparer.OrdinalIgnoreCase);
        return input.Select(x=>{
            var code=Clean(x.pcode);var name=Clean(x.name);var spec=Clean(x.pure);
            var reasons=new List<string>();
            if(x.delete is not (0 or 1) || x.is_checked is not (0 or 1))reasons.Add("状态未知");
            if(x.delete==1)reasons.Add("来源删除");
            if(x.is_checked==0)reasons.Add("来源待审核");
            if(code=="" || code.Any(char.IsControl))reasons.Add("编码缺失或异常");
            if(name=="" || name.Length>60 || name.Any(char.IsControl))reasons.Add("名称缺失或异常");
            if(codes[code].Count()>1)reasons.Add(codes[code].Any(y=>Clean(y.name)!=name)?"同码不同名":"编码重复");
            if(names[name].Count()>1){
                reasons.Add("同名多条");
                if(names[name].Any(y=>y.pure!=x.pure || y.spec!=x.spec))reasons.Add("规格冲突");
            }
            if(!Regex.IsMatch(spec,@"^(?:[1-9][0-9]*(?:[.][0-9]+)?|0[.]0*[1-9][0-9]*)\s*(?:[mM][lL]|[lL]|毫升|升)$"))reasons.Add("净含量待核");
            if(!string.IsNullOrWhiteSpace(x.spec)&&Clean(x.spec)!=spec)reasons.Add("规格待核");
            if(!Regex.IsMatch(x.pack_rate??"",@"^[1-9][0-9]*:[1-9][0-9]*$"))reasons.Add("比例异常");
            var allowed=reasons.Count==0;
            if(code!=x.pcode || name!=x.name)reasons.Add("已规范首尾空白或字符");
            if(x.catgory_id is null or <=0)reasons.Add("分类缺失");
            if(string.IsNullOrWhiteSpace(x.pack_level))reasons.Add("包装层级缺失，禁换算");
            if(string.IsNullOrWhiteSpace(x.spec))reasons.Add(allowed?"原规格空，采用净含量":"原规格空");
            if(!allowed)reasons.Add("单位待核");
            return new ProductVerdict(code,name,allowed?spec:Clean(x.spec),allowed?"个":"",
                 x.delete==1?"Archived":allowed?"Adopted":"Pending",string.Join("、",reasons));
        }).ToArray();
    }
}
