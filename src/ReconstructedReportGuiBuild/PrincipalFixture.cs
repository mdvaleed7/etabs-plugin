namespace CSiNET8PluginExample1;
internal sealed class GeometricTopologyAnalyzer
{
    internal GeometricTopologyAnalyzer(ETABSv1.cSapModel m,GravityUnits u)=>throw new NotSupportedException();
    internal readonly record struct Point(string Id,double X,double Y,double Z)
    {
        internal double Distance(Point p)=>throw new NotSupportedException();
    }
    internal Point ReadPoint(string id)=>throw new NotSupportedException();
}

internal static class ColumnPicker
{
    internal sealed record Pick(string Mark,double WidthMm,double DepthMm,bool Round);
    internal static Pick? Select(System.Windows.Forms.IWin32Window owner,ETABSv1.cSapModel model)=>throw new NotSupportedException();
    internal static string ReadSection(ETABSv1.cSapModel model,string name,double mm,ref string section,ref string material,ref double width,ref double depth)=>throw new NotSupportedException();
    internal static string ReadSection(ETABSv1.cSapModel model,string name,double mm,ref string section,ref string material,ref double width,ref double depth,ref bool? verifiedEmpty)=>throw new NotSupportedException();
}

internal sealed class DetailForceForm:Form { internal static (string Keys,string Actions,string Source) ReadGroup(ETABSv1.cSapModel m,GroupedConfinementReview.Member[] members)=>throw new NotSupportedException(); internal DetailForceForm(ETABSv1.cSapModel? m)=>throw new NotSupportedException(); }
