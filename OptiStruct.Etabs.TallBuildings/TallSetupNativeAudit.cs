using System.Data;
using System.Globalization;
using ETABSv1;

namespace CSiNET8PluginExample1;
/// <summary>Setup evidence reader. Does not enable/disable analysis or table selection, write properties, solve, save, or unlock.</summary>
internal static class TallSetupNativeAudit
{
    private const int MaxObjects=5000;
    private static void Check(int code,string label){if(code!=0)throw new InvalidDataException(label+" (ETABS return "+code+").");}
    private static bool Roster(int n,params Array?[] arrays)=>n>=0&&n<=100000&&arrays.All(a=>a?.Length==n);
    // Display tables round both periods and mass fractions. Always pair native
    // ratios with the signed records for the same finished case and mode.
    internal static TallAuditMath.ModalRecord[] ReadModes(cSapModel m,string modal) => ReadModeData(m, modal, out _);

    private static TallAuditMath.ModalRecord[] ReadModeData(cSapModel m, string modal, out SeismicReviewEngine.OtherMass[] extra)
    {
        string path=m.GetModelFilename(true);
        var units=m.GetPresentUnits();
        void VerifyCase()
        {
            int n=0,sub=0;string[] names=[];int[] states=[];bool selected=false;eLoadCaseType type=default;
            if(string.IsNullOrWhiteSpace(modal)||!m.GetModelIsLocked()||path!=m.GetModelFilename(true)||units!=m.GetPresentUnits()||
                m.Analyze.GetCaseStatus(ref n,ref names,ref states)!=0||!TallLiveEvidence.Finished(n,names,states).Contains(modal,StringComparer.Ordinal)||
                m.LoadCases.GetTypeOAPI(modal,ref type,ref sub)!=0||type!=eLoadCaseType.Modal||
                m.Results.Setup.GetCaseSelectedForOutput(modal,ref selected)!=0||!selected)
                throw new InvalidDataException("Select an exact finished modal case for output in the same locked model.");
        }
        VerifyCase();
        int count=0;string[] cases=[];
        double[] steps=[],periods=[],ux=[],uy=[],uz=[],sx=[],sy=[],sz=[],rx=[],ry=[],rz=[],srx=[],sry=[],srz=[];string[] st=[];
        Check(m.Results.ModalParticipatingMassRatios(ref count,ref cases,ref st,ref steps,ref periods,ref ux,ref uy,ref uz,
            ref sx,ref sy,ref sz,ref rx,ref ry,ref rz,ref srx,ref sry,ref srz),"Modal mass ratios");
        if(!Roster(count,cases,st,steps,periods,ux,uy,uz,sx,sy,sz,rx,ry,rz,srx,sry,srz))throw new InvalidDataException("Incomplete typed modal ratio array.");
        var ratios=Enumerable.Range(0,count).Select(i=>new TallAuditMath.RawMode(cases[i],st[i]??"",steps[i],periods[i],ux[i],uy[i],rz[i],sx[i],sy[i],srz[i])).ToArray();
        // Capture the other axes before the factor call replaces the COM arrays.
        // ExactModal validates the same case and the unique, consecutive step order.
        extra = Enumerable.Range(0, count).Where(i => string.Equals(cases[i], modal, StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => steps[i])
            .Select(i => new SeismicReviewEngine.OtherMass(uz[i], rx[i], ry[i], sz[i], srx[i], sry[i])).ToArray();
        double[] mm=[],ks=[];
        Check(m.Results.ModalParticipationFactors(ref count,ref cases,ref st,ref steps,ref periods,ref ux,ref uy,ref uz,ref rx,ref ry,ref rz,ref mm,ref ks),"Signed modal participation factors");
        if(!Roster(count,cases,st,steps,periods,ux,uy,uz,rx,ry,rz,mm,ks))throw new InvalidDataException("Incomplete typed modal signed factor array.");
        var factors=Enumerable.Range(0,count).Select(i=>new TallAuditMath.SignedMode(cases[i],st[i]??"",steps[i],periods[i],ux[i],uy[i],rz[i],mm[i],ks[i])).ToArray();
        var records=TallAuditMath.ExactModal(modal,ratios,factors);
        VerifyCase();
        return records;
    }

    internal static SeismicReviewEngine.Mode[] SeismicModes(cSapModel model, string name)
    {
        var records = ReadModeData(model, name, out var extra);
        return records.Select((r, i) => new SeismicReviewEngine.Mode(r.Number, r.Period, r.UX, r.UY, r.RZ, r.SumUX, r.SumUY)
            { SumR = r.SumRZ, Other = extra[i] }).ToArray();
    }

    internal static DataTable Read(cSapModel m,string modal,IReadOnlyList<(string Case,string Axis)> responses)
    {
        string path=m.GetModelFilename(true);var units=m.GetPresentUnits();bool locked=m.GetModelIsLocked();
        var t=new DataTable("Read-only setup observations");
        foreach(var c in new[]{"Category","Subject","Result","Evidence"})t.Columns.Add(c);
        void Row(string a,string b,string c,string d)=>t.Rows.Add(a,b,c,d);
        void Guard(string cat,string subject,Action read)
        {try{read();}catch(Exception e){Row(cat,subject,"NOT_CHECKED",e.Message);}}
        string Num(double v)=>v.ToString("G10",CultureInfo.InvariantCulture);
        Row("Model","Identity","OBSERVED",$"{path} | {units} | locked={locked}. No design compliance asserted.");
        Guard("Mass","Unnamed API source",()=>{
            var (elements, added, loads, terms) = ModelAssignmentReview.ReadMassInputs(m);
            var review=TallAuditMath.ReviewMass(elements,added,loads,terms);
            if(!review.Valid)throw new InvalidDataException(review.Message);
            Row("Mass","Unnamed source flags",review.PossibleDoubleCount?"REVIEW_POSSIBLE_DOUBLE_MASS":"REVIEW_ONLY",
                $"Elements={elements}; added={added}; load patterns={loads}. {review.Message}");
            foreach(var x in terms)Row("Mass",x.Pattern,"OBSERVED",$"factor {Num(x.Factor)}, pattern self-weight multiplier {Num(x.SelfWeightMultiplier)}");
        });
        Guard("Mass","Named source tables",()=>{
            var mass=ModelAssignmentReview.Mass(m);
            if(!mass.Columns.Contains("ETABS table")){Row("Mass","Named source roster","NOT_CHECKED","API fallback was unnamed; modal active mass source not inferred.");return;}
            if(mass.Rows.Count==0||mass.Rows.Count>500)throw new InvalidDataException("Empty or excessive mass source row roster.");
            foreach(DataRow item in mass.Rows)
                Row("Mass",Convert.ToString(item["ETABS table"])??"","OBSERVED",string.Join("; ",mass.Columns.Cast<DataColumn>()
                    .Where(c=>c.ColumnName!="ETABS table"&&!item.IsNull(c)).Select(c=>$"{c.ColumnName}={item[c]}")));
            Row("Mass","Source association","NOT_CHECKED","Raw named rows only; active modal source, load factors and total/story mass need separate confirmation.");
        });
        Guard("Modifiers","Effective factors",()=>{
            int nf=m.FrameObj.Count(),na=m.AreaObj.Count();
            if(nf<0||na<0||nf+na>MaxObjects)throw new InvalidDataException("Object inventory exceeds guarded setup-audit cap.");
            var data=ModelAssignmentReview.Modifiers(m);
            string[] fr=["A","As2","As3","J","I22","I33","Mass","Weight"];
            string[] sh=["F11","F22","F12","M11","M22","M12","V13","V23","Mass","Weight"];
            var mods=data.AsEnumerable().Select(r=>{
                string Str(string f)=>Convert.ToString(r[f])??"";
                string scope=Str("Scope");
                return new TallAuditMath.ModRow(scope,Str("Name"),Str("Section"),Str("Auto select"),Str("Read notes"),
                    (scope.StartsWith("Frame",StringComparison.Ordinal)?fr:sh).Select(f=>TallLiveEvidence.Parse(r[f])).ToArray());
            }).ToArray();
            var reports=TallAuditMath.Effective(mods);
            if(reports.Count!=nf+na)throw new InvalidDataException("Object count and modifier roster differ.");
            foreach(var r in reports)Row("Modifiers",r.Scope+" "+r.Name,r.Status,
                (r.Effective is null?"":string.Join("; ",(r.Scope=="Frame object"?fr:sh).Zip(r.Effective,(k,v)=>k+"="+Num(v)))+". ")+r.Note);
            Row("Modifiers","Scope summary","REVIEW_ONLY",$"{reports.Count} objects; {reports.Count(r=>r.DoubleReduction)} potential overlapping reductions; {reports.Count(r=>r.Effective is null)} unverified. No code/role assignment approval.");
        });

        Guard("Modal",modal,()=>{
            if(string.IsNullOrWhiteSpace(modal))throw new InvalidDataException("Select exact modal case.");
            eLoadCaseType type=default;int subtype=0;Check(m.LoadCases.GetTypeOAPI(modal,ref type,ref subtype),"Modal case type");
            if(type!=eLoadCaseType.Modal||subtype is not(1 or 2))throw new InvalidDataException("Unrecognized modal subtype.");
            bool ritz=subtype==2;int max=0,min=0,n=0;string initial="",method=ritz?"Ritz":"Eigen";string[] types=[],names=[];double[] goals=[];
            Check(ritz?m.LoadCases.ModalRitz.GetNumberModes(modal,ref max,ref min):m.LoadCases.ModalEigen.GetNumberModes(modal,ref max,ref min),"Modal mode limits");
            Check(ritz?m.LoadCases.ModalRitz.GetInitialCase(modal,ref initial):m.LoadCases.ModalEigen.GetInitialCase(modal,ref initial),"Initial case");
            if(min<0||max<1||min>max)throw new InvalidDataException("Invalid modal mode count settings.");
            if(ritz){int[] cycles=[];Check(m.LoadCases.ModalRitz.GetLoads(modal,ref n,ref types,ref names,ref cycles,ref goals),"Ritz vectors");
                if(!Roster(n,types,names,cycles,goals))throw new InvalidDataException("Ritz vector roster incomplete.");
                for(int i=0;i<n;i++)Row("Modal vector",names[i],"OBSERVED",$"{types[i]}, max cycles={cycles[i]}, target={Num(goals[i])}");}
            else{bool[] corrections=[];Check(m.LoadCases.ModalEigen.GetLoads(modal,ref n,ref types,ref names,ref goals,ref corrections),"Eigen vectors");
                if(!Roster(n,types,names,goals,corrections))throw new InvalidDataException("Eigen vector roster incomplete.");
                for(int i=0;i<n;i++)Row("Modal vector",names[i],"OBSERVED",$"{types[i]}, target={Num(goals[i])}, static correction={corrections[i]}");}
            if(types.Any(string.IsNullOrWhiteSpace)||names.Any(string.IsNullOrWhiteSpace)||goals.Any(x=>!double.IsFinite(x)))throw new InvalidDataException("Invalid modal vectors.");
            Row("Modal",modal,"OBSERVED",$"{method}; min={min}, max={max}, initial={initial}.");
            Guard("Modal source",modal,()=>Row("Modal source",modal,"OBSERVED",
                SetupReviewForm.ObservedModalMass(m,modal,ritz)+". Assignment only. Verify total and storey masses separately."));
            if(!locked)throw new InvalidDataException("Analysis results require locked model.");
            var records=ReadModes(m,modal);
            foreach(var r in records)Row("Modal result",r.Number.ToString(),"OBSERVED",$"T={Num(r.Period)} s; UX={Num(r.UX)} UY={Num(r.UY)} RZ={Num(r.RZ)}; sumX={Num(r.SumUX)} sumY={Num(r.SumUY)}; signed factors X={Num(r.SignedX)} Y={Num(r.SignedY)} RZ={Num(r.SignedRZ)}; ModalMass={Num(r.ModalMass)} (native units), ModalStiffness={Num(r.ModalStiffness)}.");
            var global=GlobalModalReview.Calculate(records.Select(r=>new GlobalModalRatio(r.Number,r.Period,r.UX,r.UY,r.RZ,r.SumUX,r.SumUY,r.SumRZ)).ToArray());
            Row("Modal result","Global sums","REVIEW_ONLY",$"Verified cumulative global UX={Num(global.TotalUX)} UY={Num(global.TotalUY)} RZ={Num(global.TotalRZ)}; first three overall global UX={Num(global.FirstThreeOverallUX??double.NaN)} UY={Num(global.FirstThreeOverallUY??double.NaN)}. Not principal-direction code evidence.");
            Row("Modal result","Near-repeated eigenvalues","REVIEW_ONLY",global.NearRepeatedPairs.Length==0?"No near-repeated adjacent periods under the numerical 1e-8 witness tolerance; principal-mode separation remains a distinct engineering check.":"Near-repeated adjacent mode pairs: "+string.Join(",",global.NearRepeatedPairs.Select(n=>$"{n}/{n+1}"))+". Modal basis inside repeated eigenspaces is not unique; do not classify by largest global ratio. Review independently classified principal mode shapes.");
        });

        foreach(var request in responses.Where(x=>!string.IsNullOrWhiteSpace(x.Case)).Distinct())
        Guard("Spectrum",request.Case,()=>{
            eLoadCaseType type=default;int subtype=0;Check(m.LoadCases.GetTypeOAPI(request.Case,ref type,ref subtype),"Spectrum case type");
            if(type!=eLoadCaseType.ResponseSpectrum)throw new InvalidDataException("Not a response-spectrum case.");
            var rs=m.LoadCases.ResponseSpectrum;string dependency="";int n=0,dt=0,modalComb=0,rigid=0,dirComb=0;string[] dirs=[],fn=[],sys=[];double[] scale=[],angle=[];
            double damp=double.NaN,f1=0,f2=0,td=0,directionFactor=0;
            Check(rs.GetModalCase(request.Case,ref dependency),"Modal dependency");
            if(string.IsNullOrWhiteSpace(dependency)||!dependency.Equals(modal,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Spectrum modal dependency differs from selected modal case.");
            Check(rs.GetLoads(request.Case,ref n,ref dirs,ref fn,ref scale,ref sys,ref angle),"Spectrum loads");
            if(!Roster(n,dirs,fn,scale,sys,angle))throw new InvalidDataException("Spectrum component roster incomplete.");
            var terms=Enumerable.Range(0,n).Select(i=>new TallAuditMath.SpectrumComponent(dirs[i],fn[i],scale[i],sys[i],angle[i])).ToArray();
            if(!TallAuditMath.ValidSpectrum(terms))throw new InvalidDataException("Invalid/ambiguous spectrum components.");
            Check(rs.GetDampType(request.Case,ref dt),"Spectrum damping type");
            // Record vendor-reported constant damping only if its query succeeds; no guessed enum semantics.
            if(rs.GetDampConstant(request.Case,ref damp)!=0||!double.IsFinite(damp)||damp<0)damp=double.NaN;
            Check(rs.GetModalComb_1(request.Case,ref modalComb,ref f1,ref f2,ref rigid,ref td),"Modal combination");
            Check(rs.GetDirComb(request.Case,ref dirComb,ref directionFactor),"Directional combination");
            if(!new[]{f1,f2,td,directionFactor}.All(double.IsFinite))throw new InvalidDataException("Nonfinite combination parameters.");
            Row("Spectrum",request.Case,"REVIEW_ONLY",$"Mapped {request.Axis}; modal={dependency}; damping type={dt}, constant query={Num(damp)}; modal comb={modalComb}/{Num(f1)}/{Num(f2)}, rigid={rigid}, td={Num(td)}; directional comb={dirComb}/{Num(directionFactor)}. No acceleration-unit/code/scaling approval.");
            foreach(var q in terms)Row("Spectrum load",request.Case,"OBSERVED",$"{q.Direction}; function={q.Function}; scale={Num(q.Scale)} (native acceleration basis); coordinate system={q.CoordinateSystem}; rotation={Num(q.RotationDeg)} deg.");
            foreach(var name in terms.Select(x=>x.Function).Distinct(StringComparer.OrdinalIgnoreCase)){
                int functions=0;double[] times=[],ordinates=[];
                Check(m.Func.GetValues(name,ref functions,ref times,ref ordinates),"Spectrum curve "+name);
                if(!Roster(functions,times,ordinates)||!TallAuditMath.ValidCurve(times,ordinates))throw new InvalidDataException("Incomplete/invalid spectrum curve.");
                Row("Spectrum curve",name,"OBSERVED",$"{functions} values; T range {Num(times[0])}..{Num(times[^1])}, max ordinate {Num(ordinates.Max())}. Ords/native units require source review.");
            }
        });
        if(m.GetModelFilename(true)!=path||m.GetPresentUnits()!=units||m.GetModelIsLocked()!=locked)
            throw new InvalidOperationException("Model identity, lock or units changed; discard setup audit.");
        return t;
    }
}
