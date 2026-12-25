using System.Data;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.ConnectedJointReview;
using static CSiNET8PluginExample1.ConnectedConfinementReview;
internal static class ConnectedConfinementChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool ok,string note){if(!ok)throw new Exception(note);n++;}
        void Reject(Action a){try{a();throw new Exception("Expected connected confinement hold");}catch(InvalidDataException){n++;}}
        Point p=new("J0",0,0,0),q=new("J1",0,0,3000);
        JointCapture Joint(bool upper)
        {
            var point=upper?q:p;var other=upper?p:q;string end=upper?"J":"I",story=upper?"L1":"L0",prefix=upper?"U":"L";string name="C";
            End E(string id,double x,double y)=>new(prefix+id,id,story,"Beam","Beam","I",point,new(prefix+id+"other",x,y,point.Z));
            End[] ends=[new(name,name,"L1","RectC","Column",end,point,other),E("A",-4000,0),E("B",4000,0),E("D",0,-4000),E("E",0,4000)];
            var r=new Roster("QA.edb","kN_m_C",new string('A',64),point.Id,point.Id,story,ends,[]);
            var caps=new List<Capacity>{new(name,end,"X",400,410,"C X source"),new(name,end,"Y",420,430,"C Y source")};
            double[] plus=upper?[120,80,150,110]:[100,130,60,70],minus=upper?[150,170,100,90]:[120,140,80,100];
            for(int k=0;k<4;k++)caps.Add(new(ends[k+1].Id,"I",k<2?"X":"Y",plus[k],minus[k],"Independent design face capacity"));
            var f=ends.Select(e=>new ActionRow(e.Id,e.NativeEnd,"ULS1","",0,e.Station,e.Id==name?(upper?-1800:-2000):0,e.Id==name?(upper?-220:150):0,e.Id==name?(upper?90:-160):0,0,0,0)).ToArray();
            return new(r,name,end,"ULS1",caps.ToArray(),f,1.4,"Actual adopted basis","Reviewed frame-only scope","Explicit terminal frame scope");
        }
        var i=Joint(false);var j=Joint(true);var section=new Section("C","RectC","M35",500,600,[0,0,-1,0,1,0,1,0,0]);
        var s=new Settings("2016 + Amd 1/2 verified project copy","Reviewed single storey and exact factored selected ULS1","Reviewed positive A sagging/B hogging, negative opposite",2700,40,35,500,500,4,4,20,10,false,true);
        var result=Build(i,j,section,s);var inp=result.Input;
        Need(inp.WidthBMm==500&&inp.DepthDMm==600&&inp.StoreyHeightMm==3000&&inp.ClearHeightMm==2700,"Actual section/storey and reviewed clear height");
        Need(inp.PuMaxKN==2000&&inp.PuMinKN==1800,"Selected-case compression signs retained");
        Need(inp.VuAnalysisX_KN==160&&inp.VuAnalysisY_KN==220,"Correct local3 B/local2 D axis mapping");
        Need(inp.SumBeamMomentCapX_KNm==320&&inp.SumBeamMomentCapY_KNm==260,"Maximum same-sense joint pair is transferred once, no cross-joint addition");
        var row=result.Demand.AsEnumerable().Single(x=>x["End"].Equals("J")&&x["Lateral axis"].Equals("X"));
        Need(Convert.ToDouble(row["Projected signed shear kN"])==-90&&Math.Abs(Convert.ToDouble(row["Beam-hinge sway - kN"])-1.4*320/3)<1e-10,"Native sign and independent beam-hinge demand");
        Need(result.Demand.Rows.Count==4&&result.Trial.AsEnumerable().All(x=>x["Status"].ToString()!.StartsWith("NOT_CHECKED"))&&result.Basis.AsEnumerable().Any(r=>r[1].ToString()!.Contains("no repeated factor")),"No trial approval and exact provenance");
        Reject(()=>Build(i,j with{Case="Other"},section,s));Reject(()=>Build(i,i,section,s));
        Reject(()=>Build(i,j,section with{Axes=[0,.70710678,-.70710678,0,.70710678,.70710678,1,0,0]},s));Reject(()=>Build(i,j,section with{Property="Other"},s));
        Reject(()=>Build(i,j,section,s with{ClearHeight=3100}));Reject(()=>Build(i,j,section,s with{Reviewed=false}));
        Reject(()=>Build(i,j,section,s with{SwayEvidence=""}));Reject(()=>Build(i,j with{Capacities=j.Capacities.Skip(1).ToArray()},section,s));
        Reject(()=>Build(i,j with{Actions=j.Actions.Skip(1).ToArray()},section,s));
        int old=n;
        JointCapture Interior(JointCapture c)
        {
            var e=c.Roster.Ends.Single(x=>x.Id=="C");var above=e.Side=="Below";
            var other=new End(c.End+"Adjacent","Adjacent",c.Roster.Story,"RectC","Column",above?"I":"J",e.Joint,new(c.End+"AdjacentOther",0,0,e.Joint.Z+(above?3000:-3000)));
            return c with{Roster=c.Roster with{Ends=[..c.Roster.Ends,other]},Capacities=[..c.Capacities,new(other.Id,other.NativeEnd,"X",180,180,"Independent PM at -1000kN"),new(other.Id,other.NativeEnd,"Y",180,180,"Independent PM at -1000kN")],Actions=[..c.Actions,new(other.Id,other.NativeEnd,c.Case,"",0,other.Station,-1000,0,0,0,0,0)]};
        }
        var ii=Interior(i);var jj=Interior(j);
        var rows=new[]{ii,jj}.SelectMany(c=>new[]{"X","Y"}.SelectMany(axis=>new[]{"+","-"}.Select(sense=>
        {
            End Side(string k)=>c.Roster.Ends.Single(x=>x.Side==k);
            var bc=Side("Below");var ac=Side("Above");double A(End e)=>-c.Actions.Single(x=>x.Member==e.Id).P;double sign=sense=="+"?1:-1;
            return new ConnectedCodeChecks.Face(c.End,axis,sense,Side("-"+axis).Id,Side("+"+axis).Id,bc.Id,ac.Id,A(bc),A(ac),sign*450,sign*520,-sign*200,
                400,450,1.2,1.4,160,"Example arithmetic; independently reviewed adopted clause required","Reviewed PM and signed face-force basis","Reviewed effective area & confinement classification","Reviewed column shear resistance worksheet");
        }))).ToArray();
        var cr=ConnectedCodeChecks.Build(ii,jj,section,s,rows,true);
        var rr=cr.AsEnumerable().Single(x=>x["End"].Equals("J")&&x["Axis"].Equals("X")&&x["Sense"].Equals("-"));
        Need(cr.Rows.Count==8&&Math.Abs(Convert.ToDouble(rr["Column / beam ratio"])-590d/320)<1e-10,"SCWB opposed exact beam and actual two-column sum independent hand ratio");
        Need(Math.Abs(Convert.ToDouble(rr["Joint demand kN"])-770)<1e-10&&Math.Abs(Convert.ToDouble(rr["Joint resistance kN"])-1.2*Math.Sqrt(35)*400*450/1000)<1e-10,"Independent joint signed face equilibrium and MPa-area conversion");
        Need(Convert.ToDouble(rr["Column demand kN"])>149&&rr["Column arithmetic"].ToString()!.Contains("Within"),"Existing selected-case demand plus reviewed independent column resistance");
        Need(cr.AsEnumerable().All(x=>x["Qualification"].ToString()!.StartsWith("NOT CHECKED")),"No complete design compliance inferred despite arithmetic");
        Reject(()=>ConnectedCodeChecks.Build(i,j,section,s,rows,true));Reject(()=>ConnectedCodeChecks.Build(ii,jj,section,s,rows.Skip(1).ToArray(),true));
        Reject(()=>ConnectedCodeChecks.Build(ii,jj,section,s,[rows[0] with{BelowCompressionKN=0},..rows.Skip(1)],true));
        Reject(()=>ConnectedCodeChecks.Build(ii,jj,section,s,[rows[0] with{ScwbFactor=1.2},..rows.Skip(1)],true));
        Reject(()=>ConnectedCodeChecks.Build(ii,jj,section,s,[rows[0] with{EffectiveDepthMm=900},..rows.Skip(1)],true));
        Reject(()=>ConnectedCodeChecks.Build(ii,jj,section,s,[rows[0] with{ColumnReactionKN=200},..rows.Skip(1)],true));
        Reject(()=>ConnectedCodeChecks.Build(ii,jj,section,s,[rows[0] with{ColumnReactionKN=-1000},..rows.Skip(1)],true));
        Reject(()=>ConnectedCodeChecks.Build(ii,jj,section,s,[rows[0] with{ClauseEvidence=""},..rows.Skip(1)],true));
        Reject(()=>ConnectedCodeChecks.Build(ii,jj,section,s,rows,false));
        var fail=ConnectedCodeChecks.Build(ii,jj,section,s,[rows[0] with{ColumnShearResistanceKN=10,StressFactor=.01},..rows.Skip(1)],true);
        Need(fail.Rows[0]["Column arithmetic"].ToString()!.Contains("Exceeds")&&fail.Rows[0]["Joint arithmetic"].ToString()!.Contains("Exceeds"),"Explicit below-resistance negative witness");
        Console.WriteLine($"PASS {n-old} new connected code worksheet checks.");
        Console.WriteLine($"PASS {n} fresh two-joint confinement evidence checks.");
    }
}
