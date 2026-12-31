namespace HWJY.Marketing.Engagement;

internal static class Mkt04Rights
{
    internal static bool PhysicalTrial => Environment.GetEnvironmentVariable("HWJY_MKT04")=="physical-trial";
    internal static string Reason(string state,bool returned,bool opened)
    {
        if(state=="unknown") return "QueryOriginal";
        if(opened) return "OpenedReview";
        if(!returned) return "Observed";
        return state switch {
            "redeemed"=>"RedeemedReview",
            "confirmed"=>"ReceivedReview",
            "claimed"=>"ClaimedReview",
            "won"=>"FrozenReview",
            "void"=>"Voided",
            _=>"QualificationLost"
        };
    }
}
