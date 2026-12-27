using ETABSv1;

namespace CSiNET8PluginExample1;

internal static partial class DirectionSweep
{
    internal static string[] SelectedModalCases(cSapModel model)
    {
        if (!model.GetModelIsLocked()) return [];
        int n = 0, count = 0;
        string[] names = [], all = [];
        int[] states = [];
        if (model.LoadCases.GetNameList(ref n, ref names, eLoadCaseType.Modal) != 0 || n < 0 || names?.Length != n ||
            names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != n ||
            model.Analyze.GetCaseStatus(ref count, ref all, ref states) != 0)
            throw new InvalidDataException("Cannot verify the modal case roster.");
        var finished = TallLiveEvidence.Finished(count, all, states);
        var selected = new List<string>();
        foreach (string name in names)
        {
            if (!finished.Contains(name, StringComparer.Ordinal)) continue;
            bool enabled = false;
            if (model.Results.Setup.GetCaseSelectedForOutput(name, ref enabled) != 0)
                throw new InvalidDataException("Cannot verify output selection for " + name);
            if (enabled) selected.Add(name);
        }
        return selected.ToArray();
    }

    internal static Dictionary<string, Mode[]> Load(cSapModel model)
    {
        // ETABS can include other, unselected cases in the factor arrays. Pair
        // ratios and signed factors only for the exact, selected case identities.
        var selected = SelectedModalCases(model);
        if (selected.Length == 0)
            throw new InvalidOperationException("Select a finished modal case for output in ETABS.");
        var result = selected.ToDictionary(name => name, name => TallSetupNativeAudit.ReadModes(model, name)
            .Select(r => r.ModalMass > 1e-12
                ? new Mode(r.Number, r.Period, r.SignedX, r.SignedY, r.ModalMass, r.SignedRZ)
                : throw new InvalidDataException($"Invalid modal mass for {name}, mode {r.Number}.")).ToArray());
        if (!selected.SequenceEqual(SelectedModalCases(model)))
            throw new InvalidDataException("Modal output selection changed during the read.");
        return result;
    }
}
