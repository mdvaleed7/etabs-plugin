using System.Data;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.SeismicReviewEngine;
internal static class DriftChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool b,string note){if(!b)throw new Exception(note);n++;}
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-8;
        (string,double)[] levels=[("Base",0),("L1",4)];
        Motion[] upper=[new("U1",.024,0,-.005),new("U2",3,3,.010),new("U3",5,0,.001)];
        Motion[] lower=[new("L1",.026,0,.003),new("L2",3,3,.001),new("L3",5,0,-.012)];
        Dictionary<string,string[]> expected=new(){["Base"]=["L1","L2","L3"],["L1"]=["U1","U2","U3"]};
        DataRow Review(Motion[] u,Motion[] l,bool concurrent=true,string caseName="EQX",IReadOnlyDictionary<string,string[]>? roster=null)
            =>Drifts(levels,[("Base","single",l),("L1","single",u)],250,250,caseName,concurrent,roster??expected,.05).Rows[0];
        var strict=Drifts(levels,[("Base","single",lower),("L1","single",upper)],250,250,"EQX",true,expected).Rows[0];
        Need(strict.IsNull("|Δu| / h")&&strict["Basis"].ToString()!.Contains("0.001 mm"),"Default 1 micrometre pairing holds 2 mm offset");
        var r=Review(upper,lower);
        Need((int)r["Pairs"]==3&&Near((double)r["Peak |Δu| (mm)"],13)&&Near((double)r["|Δu| / h"],.013/4), "Independent signed opposite direction 13 mm, matched across prior grid boundary");
        Need((string)r["Signed governing upper"]=="U3"&&(string)r["Signed governing lower"]=="L3"&&Near((double)r["Signed Δu (mm)"],13),"Signed governing IDs and signed difference");
        Need((string)r["Peak movement joint"]=="U2"&&Near((double)r["Peak |u| (mm)"],10),"Independent movement governor");
        Need((string)r["Magnitude upper"]=="U3"&&(string)r["Magnitude lower"]=="L3"&&Near((double)r["Peak Δ|u| (mm)"],11),"Absolute magnitude difference independently identified");
        Need((string)r["Case"]=="EQX"&&(string)r["Step"]=="single"&&(string)r["Lower storey"]=="Base","Exact case, step and lower level");
        Need(Review(upper.Take(2).ToArray(),lower).IsNull("|Δu| / h"),"Incomplete upper held");
        Need(Review(upper,lower.Take(2).ToArray()).IsNull("Δ|u| / h"),"Incomplete lower held");
        Need(Review(upper,lower.Select(x=>x.Name=="L1"?x with{X=.07,Y=.04}:x).ToArray()).IsNull("|Δu| / h"),"Euclidean 50 mm outside radius held");
        Need(Review(upper,lower.Append(new Motion("L4",.02,0,.002)).ToArray(),true,"EQX",new Dictionary<string,string[]>{{"Base",["L1","L2","L3","L4"]},{"L1",["U1","U2","U3"]}}).IsNull("|Δu| / h"),"Ambiguous coordinate matches held");
        Need(Review(upper,lower,false).IsNull("|Δu| / h")&&Review(upper,lower,false).IsNull("|u| / H"),"Spectrum/envelope does not infer ratios");
        Need(Review(upper,lower.Select(x=>x.Name=="L1"?x with {U=double.NaN}:x).ToArray()).IsNull("|Δu| / h"),"Nonfinite input held");
        var cross=Drifts(levels,[("Base","A",lower),("L1","B",upper)],250,250,"EQX",true,expected);
        Need(cross.Rows.Count==2&&cross.AsEnumerable().All(x=>x.IsNull("|Δu| / h")),"No cross-step pairing");
        var mixed=Drifts(levels,[("Base","A",lower),("Base","A",lower),("L1","A",upper)],250,250,"EQX",true,expected);
        Need(mixed.Rows[0].IsNull("|Δu| / h"),"Duplicate groups held");
        var empty=Drifts(levels,[],250,250,"EQX",false,expected);
        Need(empty.Rows.Count==1&&empty.Rows[0].IsNull("|Δu| / h"),"Empty selected output returns explicit hold row");
        var neg=Review([new("U1",.024,0,-.020),upper[1],upper[2]],lower);
        Need(Near((double)neg["Signed Δu (mm)"],-23),"Negative governing sign retained");
        var t=new DataTable();t.Columns.Add("StepType");t.Columns.Add("StepNumber");t.Columns.Add("StepLabel");
        Need(DriftEvidence.Step(t.Rows.Add("Single Value","0","")).SingleStatic&&!DriftEvidence.Step(t.Rows.Add("Max","0","")).SingleStatic&&!DriftEvidence.Step(t.Rows.Add("Single Value","1","")).SingleStatic,"Explicit single-value identity only");
        Console.WriteLine($"PASS {n} fresh signed drift evidence checks.");
    }
}
