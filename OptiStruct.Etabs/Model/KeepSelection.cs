using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Puts the user's selection back after a table read. ETABS 24 clears it on every GetTableForDisplayArray call
/// (seen live in 24.0.0), which made "Selected objects only" lose its objects half way through a preview.
/// </summary>
internal sealed class KeepSelection : IDisposable
{
    private readonly cSapModel _model;
    private readonly (int Type, string Name)[] _before;

    internal KeepSelection(cSapModel model) => (_model, _before) = (model, Read(model));

    private static (int Type, string Name)[] Read(cSapModel model)
    {
        int n = 0; int[] types = []; string[] names = [];
        // A failed or empty read leaves nothing to put back.
        return model.SelectObj.GetSelected(ref n, ref types, ref names) == 0 && n > 0 && types?.Length == n && names?.Length == n
            ? types.Zip(names).ToArray() : [];
    }

    public void Dispose()
    {
        if (_before.Length == 0) return;
        foreach (var (type, name) in _before.Except(Read(_model)))
            // ponytail: points, frames, shells and links; ETABS has no other object type these tools read.
            _ = type switch
            {
                1 => _model.PointObj.SetSelected(name, true),
                2 => _model.FrameObj.SetSelected(name, true),
                5 => _model.AreaObj.SetSelected(name, true),
                7 => _model.LinkObj.SetSelected(name, true),
                _ => 0
            };
    }
}
