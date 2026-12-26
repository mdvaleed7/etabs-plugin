using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal static partial class DirectionSweep
{
    internal static Dictionary<string, Mode[]> Load(cSapModel model)
    {
        if (!model.GetModelIsLocked())
            throw new InvalidOperationException("Run modal analysis in ETABS first.");
        int n = 0;
        string[] cases = [], steps = [];
        double[] numbers = [], periods = [], x = [], y = [], z = [], rx = [], ry = [], rz = [], mass = [], stiffness = [];
        int code = model.Results.ModalParticipationFactors(ref n, ref cases, ref steps, ref numbers, ref periods,
            ref x, ref y, ref z, ref rx, ref ry, ref rz, ref mass, ref stiffness);
        if (code != 0 || n < 1 || cases?.Length != n || steps?.Length != n || numbers?.Length != n || periods?.Length != n ||
            x?.Length != n || y?.Length != n || mass?.Length != n)
            throw new InvalidOperationException($"No complete modal results (ETABS code {code}). Select analysed modal cases for output in ETABS.");
        // An excluded modal case can still return participation factors with zero step numbers.
        if (numbers.Any(step => step == 0))
            throw new InvalidDataException("ETABS returned zero mode numbers. Select the analysed modal cases for output in ETABS, then reload.");
        int count=0;string[] names=[];int[] state=[];
        if(model.Analyze.GetCaseStatus(ref count,ref names,ref state)!=0)throw new InvalidDataException("Cannot read exact modal case status.");
        var finished=TallLiveEvidence.Finished(count,names,state);
        foreach(var name in cases.Distinct(StringComparer.Ordinal))
        {
            eLoadCaseType kind=default;int subtype=0;bool selected=false;
            if(string.IsNullOrWhiteSpace(name)||!finished.Contains(name)||
                model.LoadCases.GetTypeOAPI(name,ref kind,ref subtype)!=0||kind!=eLoadCaseType.Modal||
                model.Results.Setup.GetCaseSelectedForOutput(name,ref selected)!=0||!selected)
                throw new InvalidDataException("Modal case must be exact, Finished and selected: "+name);
        }
        return Enumerable.Range(0, n).GroupBy(i => cases[i]).ToDictionary(g => g.Key, g => g.Select(i =>
        {
            double step = numbers[i];
            if (string.IsNullOrWhiteSpace(cases[i]) || !steps[i].Equals("Mode",StringComparison.OrdinalIgnoreCase) || step < 1 || step != Math.Truncate(step) ||
                !double.IsFinite(periods[i]) || periods[i] <= 0 || !double.IsFinite(mass[i]) || mass[i] <= 1e-12 ||
                !double.IsFinite(x[i]) || !double.IsFinite(y[i]))
                throw new InvalidDataException($"Invalid participation factors, period or mass at result {i + 1}.");
            return new Mode(checked((int)step), periods[i], x[i], y[i], mass[i],
                rz?.Length == n && double.IsFinite(rz[i]) ? rz[i] : null);
        }).OrderBy(m => m.Number).ToArray());
    }
}
