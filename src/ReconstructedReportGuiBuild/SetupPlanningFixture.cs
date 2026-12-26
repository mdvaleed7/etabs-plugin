// Compile-only UI/native read boundary, methods never execute.
using System.Data;
namespace ETABSv1
{
    public partial class cSapModel { public int SetModelIsLocked(bool locked)=>throw new NotSupportedException(); public FilePort File=>throw new NotSupportedException(); public LoadPatternPort LoadPatterns=>throw new NotSupportedException(); public FuncPort Func=>throw new NotSupportedException(); }
    public class StaticLinearPort { public int GetLoads(string c,ref int n,ref string[] t,ref string[] names,ref double[] f)=>throw new NotSupportedException(); }
    public class SpectrumPort
    {
        public int GetModalCase(string c,ref string m)=>throw new NotSupportedException();
        public int GetDampType(string c,ref int dt)=>throw new NotSupportedException();
        public int GetDampConstant(string c,ref double d)=>throw new NotSupportedException();
        public int GetModalComb_1(string c,ref int mc,ref double f1,ref double f2,ref int r,ref double td)=>throw new NotSupportedException();
        public int GetDirComb(string c,ref int dc,ref double f)=>throw new NotSupportedException();
        public int GetEccentricity(string c,ref double e)=>throw new NotSupportedException();
    }
    public class FilePort { public int Save(string path)=>throw new NotSupportedException(); }
    public class FuncPort { public int GetValues(string f,ref int n,ref double[] p,ref double[] o)=>throw new NotSupportedException(); }

    public class LoadPatternPort
    {
        public int GetNameList(ref int n,ref string[] names)=>throw new NotSupportedException();
        public int GetSelfWTMultiplier(string p,ref double sw)=>throw new NotSupportedException();
    }
}
namespace CSiNET8PluginExample1
{
    internal static class ModelAssignmentReview { internal static DataTable NamedMassEvidence(ETABSv1.cSapModel m)=>throw new NotSupportedException(); internal static DataTable Modifiers(ETABSv1.cSapModel m)=>throw new NotSupportedException(); internal static DataTable EffectiveModifiers(ETABSv1.cSapModel m)=>throw new NotSupportedException(); internal static DataTable Mass(ETABSv1.cSapModel m)=>throw new NotSupportedException(); }
    internal sealed class GravityUnits { public double Metres=>throw new NotSupportedException(); public double Kilonewtons=>throw new NotSupportedException();public static GravityUnits From(string s)=>throw new NotSupportedException(); public static GravityUnits From(ETABSv1.eUnits u)=>throw new NotSupportedException(); }
    internal static class LegacyDialogPresentation { internal static bool IsDark(Form f)=>throw new NotSupportedException();internal static void Show(Form f,IntPtr h,bool dark)=>throw new NotSupportedException(); }
    internal sealed partial class SetupReviewForm:Form
    {
        internal SetupReviewForm(ETABSv1.cSapModel m,int step)=>throw new NotSupportedException();
        private readonly ETABSv1.cSapModel _model=new();
        private readonly Label _note=new();private readonly Label _status=new();private readonly string? _initialModifierBasis=null;
        private readonly string _file="",_units="";
        private static void Check(int c,string msg)=>throw new NotSupportedException();
        private static void Require(bool test,string msg)=>throw new NotSupportedException();
        private static DataTable Table(string title,params string[] fields)=>throw new NotSupportedException();
        private static string NameOf(Control c)=>throw new NotSupportedException();
        private ComboBox Choice(string label,string[] options,int selected=0,bool editable=false)=>throw new NotSupportedException();
        private T Field<T>(string label,T c)where T:Control=>throw new NotSupportedException();
        private CheckBox Toggle(string label,bool initial=false)=>throw new NotSupportedException();
        private NumericUpDown Number(string l,decimal value,decimal min=0,decimal max=1000,int digits=0)=>throw new NotSupportedException();
        private string[] CaseNames(ETABSv1.eLoadCaseType type)=>throw new NotSupportedException();
        private sealed record Excitation(string Direction,string Function,double Factor,string System,double Angle);
        private Excitation[] ReadExcitation(string c)=>throw new NotSupportedException();
        private void ApplyExcitation(string c,Excitation[] terms)=>throw new NotSupportedException();
        private void NextLine()=>throw new NotSupportedException();
        private void Command(string title,Action action,bool preserveReadOnly=false)=>throw new NotSupportedException();
        private void Present(DataTable data,string description,Action? write=null)=>throw new NotSupportedException();
        private static bool Same(double[] a,double[] b)=>throw new NotSupportedException();private static void WriteText(string a,string b)=>throw new NotSupportedException();private void Snapshot()=>throw new NotSupportedException();
        private void CheckSnapshot()=>throw new NotSupportedException();
    }
}
