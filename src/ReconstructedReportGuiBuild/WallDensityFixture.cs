// Compile-only ports for the actual read-only wall density route; no callable ETABS runtime.
using System.Data;
namespace ETABSv1
{
    public enum eItemTypeElm{ObjectElm,GroupElm}
    public enum eLoadCaseType{LinearStatic,ResponseSpectrum,Modal}
    public enum eFrameDesignOrientation{Column,Beam}
    public enum eAreaDesignOrientation{Floor,Wall}
    public enum eWallPropType{Specified}
    public enum eShellType{Thin,ShellThin,ShellThick,Membrane}
    public enum eSlabType{Slab}
    public enum eMatType{Concrete}
    public partial class cSapModel
    {
        public AnalyzePort Analyze=>throw new NotSupportedException();
        public CasePort LoadCases=>throw new NotSupportedException();
        public StoryPort Story=>throw new NotSupportedException();
        public ResultPort Results=>throw new NotSupportedException();
        public PropFramePort PropFrame=>throw new NotSupportedException();
        public PropMaterialPort PropMaterial=>throw new NotSupportedException();
        public GroupPort GroupDef=>throw new NotSupportedException();
        public ComboPort RespCombo=>throw new NotSupportedException();
        public FramePort FrameObj=>throw new NotSupportedException();
        public PointPort PointObj=>throw new NotSupportedException();
        public AreaPort AreaObj=>throw new NotSupportedException();
        public PropAreaPort PropArea=>throw new NotSupportedException();
    }
    public class AnalyzePort { public int GetRunCaseFlag(ref int n,ref string[] cases,ref bool[] flags)=>throw new NotSupportedException(); public int RunAnalysis()=>throw new NotSupportedException(); public int GetCaseStatus(ref int n,ref string[] names,ref int[] states)=>throw new NotSupportedException(); }
    public class CasePort { public int Delete(string name)=>throw new NotSupportedException(); public int GetTypeOAPI(string name,ref eLoadCaseType kind,ref int subtype)=>throw new NotSupportedException(); public int GetNameList(ref int n,ref string[] names)=>throw new NotSupportedException(); public int GetNameList(ref int n,ref string[] names,eLoadCaseType kind)=>throw new NotSupportedException(); public StagedCasePort StaticNonlinearStaged=>throw new NotSupportedException(); public StaticLinearPort StaticLinear=>throw new NotSupportedException(); public SpectrumPort ResponseSpectrum=>throw new NotSupportedException(); }
    public class StoryPort { public int GetNameList(ref int n,ref string[] names)=>throw new NotSupportedException(); }
    public class ResultPort
    {
        public int JointDispl(string id,eItemTypeElm type,ref int n,ref string[] objects,ref string[] elements,ref string[] cases,ref string[] steps,
            ref double[] numbers,ref double[] x,ref double[] y,ref double[] z,ref double[] rx,ref double[] ry,ref double[] rz)=>throw new NotSupportedException();
        public int PierForce(ref int n,ref string[] stories,ref string[] objects,ref string[] cases,ref string[] locations,ref double[] p,ref double[] v2,ref double[] v3,ref double[] t,ref double[] m2,ref double[] m3)=>throw new NotSupportedException(); public int FrameForce(string id,eItemTypeElm type,ref int n,ref string[] objs,ref double[] x,ref string[] elems,ref double[] y,ref string[] cases,ref string[] steps,ref double[] sn,ref double[] p,ref double[] v2,ref double[] v3,ref double[] t,ref double[] m2,ref double[] m3)=>throw new NotSupportedException(); public SetupPort Setup=>throw new NotSupportedException(); public int ModalParticipationFactors(ref int n,ref string[] c,ref string[] s,ref double[] nums,ref double[] periods,ref double[] x,ref double[] y,ref double[] z,ref double[] rx,ref double[] ry,ref double[] rz,ref double[] m,ref double[] k)=>throw new NotSupportedException(); }
    public class SetupPort { public int GetCaseSelectedForOutput(string name,ref bool selected)=>throw new NotSupportedException(); }
    public class GroupPort { public int GetNameList(ref int n,ref string[] names)=>throw new NotSupportedException();public int GetAssignments(string name,ref int n,ref int[] types,ref string[] ids)=>throw new NotSupportedException(); }
    public class ComboPort { public int GetNameList(ref int n,ref string[] names)=>throw new NotSupportedException(); }
    public class PropFramePort { public int GetModifiers(string id,ref double[] values)=>throw new NotSupportedException(); public int SetModifiers(string id,ref double[] values)=>throw new NotSupportedException(); public int GetMaterial(string prop,ref string material)=>throw new NotSupportedException(); }
    public class PropMaterialPort { public int GetTypeOAPI(string material,ref eMatType type,ref int symmetry)=>throw new NotSupportedException(); }
    public class PointPort { public int GetConnectivity(string p,ref int n,ref int[] t,ref string[] ids,ref int[] nums)=>throw new NotSupportedException(); public int GetLabelFromName(string p,ref string l,ref string s)=>throw new NotSupportedException(); }
    public class FramePort
    {
        public int GetEndLengthOffset(string id,ref bool auto,ref double i,ref double j,ref double rigid)=>throw new NotSupportedException();
        public int GetModifiers(string id,ref double[] values)=>throw new NotSupportedException(); public int SetModifiers(string id,ref double[] values)=>throw new NotSupportedException(); public int GetSelected(string id,ref bool selected)=>throw new NotSupportedException();
        public int GetSection(string id,ref string prop,ref string auto)=>throw new NotSupportedException();
        public int GetLabelFromName(string id,ref string label,ref string story)=>throw new NotSupportedException();
        public int GetMaterialOverwrite(string id,ref string material)=>throw new NotSupportedException();
        public int GetNameList(ref int n,ref string[] ids)=>throw new NotSupportedException();
        public int GetNameListOnStory(string story,ref int n,ref string[] ids)=>throw new NotSupportedException();
        public int GetPoints(string id,ref string a,ref string b)=>throw new NotSupportedException();
        public int GetDesignOrientation(string id,ref eFrameDesignOrientation o)=>throw new NotSupportedException();
        public int GetPier(string id,ref string pier)=>throw new NotSupportedException();
        public int GetTransformationMatrix(string id,ref double[] tr,bool global)=>throw new NotSupportedException();
    }
    public class AreaPort
    {
        public int GetModifiers(string id,ref double[] values)=>throw new NotSupportedException(); public int SetModifiers(string id,ref double[] values)=>throw new NotSupportedException(); public int GetSelected(string id,ref bool selected)=>throw new NotSupportedException(); public int GetLabelFromName(string id,ref string label,ref string story)=>throw new NotSupportedException();
        public int GetMaterialOverwrite(string id,ref string material)=>throw new NotSupportedException();
        public int GetNameList(ref int n,ref string[] ids)=>throw new NotSupportedException();
        public int GetNameListOnStory(string story,ref int n,ref string[] ids)=>throw new NotSupportedException();
        public int GetPoints(string id,ref int n,ref string[] ids)=>throw new NotSupportedException();
        public int GetDesignOrientation(string id,ref eAreaDesignOrientation o)=>throw new NotSupportedException();
        public int GetPier(string id,ref string pier)=>throw new NotSupportedException();
        public int GetAllAreas(ref int n,ref string[] names,ref eAreaDesignOrientation[] types,ref int vertices,ref int[] ends,ref string[] labels,ref double[] x,ref double[] y,ref double[] z)=>throw new NotSupportedException();
        public int GetOpening(string name,ref bool opening)=>throw new NotSupportedException();
        public int GetProperty(string name,ref string property)=>throw new NotSupportedException();
    }
    public class PropAreaPort
    {
        public int GetModifiers(string id,ref double[] values)=>throw new NotSupportedException(); public int SetModifiers(string id,ref double[] values)=>throw new NotSupportedException();
        public int GetSlab(string prop,ref eSlabType slab,ref eShellType shell,ref string material,ref double thickness,ref int color,ref string notes,ref string guid)=>throw new NotSupportedException();
        public int GetWall(string property,ref eWallPropType wall,ref eShellType shell,ref string material,ref double thickness,ref int color,ref string notes,ref string guid)=>throw new NotSupportedException();
    }
}
namespace CSiNET8PluginExample1
{
    internal static class AnalysisTables
    {
        internal static DataTable Read(ETABSv1.cSapModel m,string name)=>throw new NotSupportedException();
        internal static string Required(DataRow row,string key)=>throw new NotSupportedException();
        internal static double Value(DataRow row,string key)=>throw new NotSupportedException();
    }
    // Signatures for the unhosted GUI compile only. No simulated ETABS results.
    internal static class TallTypedResults
    {
        internal static int[] ExactRows(string name,int count,string[]? cases,string[]? types,double[]? steps)=>throw new NotSupportedException();
    }
    internal static class TallSetupNativeAudit
    {
        internal static TallAuditMath.ModalRecord[] ReadModes(ETABSv1.cSapModel model,string modal)=>throw new NotSupportedException();
    }
    internal static class EccentricityWriteForm
    {
        internal sealed record Table(int Version,string[] Fields,string[] Units,bool[] Importable,string[][] Rows);
        internal static Table ReadTable(ETABSv1.cSapModel model,string key)=>throw new NotSupportedException();
    }
    internal static class TallLiveEvidence { internal static HashSet<string> Finished(int n,string[] names,int[] states)=>throw new NotSupportedException(); }
    internal sealed partial class SeismicReviewForm
    {
        private readonly ETABSv1.cSapModel _model=new();
        private readonly int _step=11;
        private readonly string _file="";private readonly ETABSv1.eUnits _display=default;
        private readonly ComboBox _sx=new(),_sy=new(),_zone=new(),_load=new(),_floor=new(),_direction=new();
        private readonly NumericUpDown _drift=new(),_displacement=new(),_driftTolerance=new();
        private readonly CheckBox _driftToleranceReviewed=new();
        private readonly ComboBox _signedFrame=new(),_signedPier=new(),_signedStory=new();
        private readonly TextBox _signedBasis=new();
        private readonly double _base=0;private bool AlongX=>throw new NotSupportedException();
        private void CheckUnits(DataTable t,bool f,params string[] keys)=>throw new NotSupportedException();
        private void NativeEdgeDriftEvidence()=>throw new NotSupportedException();
        private void NativeConcurrentStoryWitness()=>throw new NotSupportedException();
        private readonly NumericUpDown _area=new(),_ratio=new(),_target=new(),_dx=new(),_dy=new();
        private readonly Label _status=new();
        private sealed record Storey(string Name,double ElevationM);
        private readonly Storey[] _stories=[];
        private sealed record Units(double Metres){public double Kilonewtons=>throw new NotSupportedException();}
        private readonly Units _units=new(1);
        private double Cut=>throw new NotSupportedException();
        private enum Layer{Outline,Omitted,Solid,Arrow,Marker}
        private sealed record Stroke(double X1,double Y1,double X2,double Y2,Layer Kind=Layer.Outline,string Label="");
        private Dictionary<string,(double X,double Y,double Z)> Points()=>throw new NotSupportedException();
        private void ShowTable(string title,DataTable table)=>throw new NotSupportedException();
        private void Plot(string title,string legend,List<(string Name,List<Stroke> Lines)> plots,bool animateMode=false)=>throw new NotSupportedException();
    }
}
