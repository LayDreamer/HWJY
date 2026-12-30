using System.Globalization;

namespace HWJY.Marketing;

// A synthetic packing list independent of the conversion factors. The last box is
// deliberately incomplete in both batches. No missing member may be extrapolated.
internal static class SamplePacking
{
    private static readonly int[][] Old =
    [
        [1,2,3,4,5,6], [7,8,9,10,11,12], [13,14,15,16,17,18], [19,20,21,22,23,24],
        [25,26,27,28,29,30], [31,32,33,34,35,36], [37,38,39,40,41,42],
        [43,44,45,46,47,48], [49,50,51,52,53,54], [55,56,57,58,59,60],
        [61,62,63,64,65,66], [67,68,69,70,71,72], [73,74,75,76,77,78],
        [79,80,81,82,83,84], [85,86,87,88,89,90], [91,92,93,94,95,96], [97,98,99,100]
    ];

    private static readonly int[][] New =
    [
        [1,2,3,4,5,6,7,8,9,10,11,12], [13,14,15,16,17,18,19,20,21,22,23,24],
        [25,26,27,28,29,30,31,32,33,34,35,36], [37,38,39,40,41,42,43,44,45,46,47,48],
        [49,50,51,52,53,54,55,56,57,58,59,60], [61,62,63,64,65,66,67,68,69,70,71,72],
        [73,74,75,76,77,78,79,80,81,82,83,84], [85,86,87,88,89,90,91,92,93,94,95,96],
        [97,98,99,100]
    ];

    internal static bool Enabled(string profile) =>
        Environment.GetEnvironmentVariable("HWJY_I01") == profile &&
        Environment.GetEnvironmentVariable("HWJY_I01_SAMPLE") == "split-v1";

    internal static IEnumerable<(int Box, int Bottle)> Manifest(string batch)
    {
        var boxes = batch switch { "OLD-01" => Old, "NEW-01" => New, _ => [] };
        for (int i = 0; i < boxes.Length; ++i)
            foreach (var bottle in boxes[i])
                yield return (i + 1, bottle);
    }

    internal static string Physical(string product, string batch, int bottle) =>
        $"{product}:{batch}:{bottle.ToString("D3", CultureInfo.InvariantCulture)}";
}
