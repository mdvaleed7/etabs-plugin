namespace CSiNET8PluginExample1;
internal static class UiTheme { internal static Color NavyDark=>throw new NotSupportedException(); internal static void Apply(Form f)=>throw new NotSupportedException(); }
internal static class LoadStudies { internal static (string Mark,double Compression,double Moment,string Source) PierAction(System.Data.DataRow r, ETABSv1.eUnits u)=>throw new NotSupportedException(); }
internal sealed class ToolModelPickerBar : Panel
{
    internal event Action<ETABSv1.cSapModel?, int, string>? ModelChanged;
    internal ToolModelPickerBar(ETABSv1.cSapModel? initialModel, string hint = "") { _ = initialModel; _ = hint; _ = ModelChanged; }
}
