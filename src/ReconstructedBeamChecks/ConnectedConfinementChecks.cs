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
        int aciOld=n;
        var ai=ii with{Target=1.2};var aj=jj with{Target=1.2};
        var ag=new[]{ai,aj}.SelectMany(c=>c.Roster.Ends.Where(e=>e.Kind=="Beam").Select(e=>new ConnectedAciSmfReview.BeamGeometry(c.End,e.Side,e.Id,e.Side.EndsWith("X")?500:400,600,3000,20,"Reviewed centered continuous Grade60 beam widths, actual reinforcement and extension"))).ToArray();
        var ac=new[]{ai,aj}.SelectMany(c=>new[]{"X","Y"}.SelectMany(axis=>new[]{"+","-"}.Select(sense=>
        {
            var bc=c.Roster.Ends.Single(x=>x.Side=="Below");var up=c.Roster.Ends.Single(x=>x.Side=="Above");
            double Ax(End e)=>-c.Actions.Single(x=>x.Member==e.Id).P;
            double Prob(string side){var b=c.Roster.Ends.Single(x=>x.Side==side);var m=c.Capacities.Single(x=>x.Member==b.Id&&x.Axis==axis);return 1.3*(sense=="+"?m.Positive:m.Negative);}
            return new ConnectedAciSmfReview.CaseRow(c.End,axis,sense,Ax(bc),Ax(up),800,950,Prob("-"+axis),Prob("+"+axis),200,"Independent nominal joint face strengths with exact axial and slab basis","Review probable 1.25fy beam hinge mechanism and column shear transfer");
        }))).ToArray();
        string scope="Reviewed ACI-19 normalweight Grade60 interior SMF, centered continuous columns/beam and reinforcement scope";
        var ar=ConnectedAciSmfReview.Build(ai,aj,section,ag,ac,4000,scope,true);
        var x=ar.Checks.AsEnumerable().Single(r=>r["End"].Equals("J")&&r["Axis"].Equals("X")&&r["Sense"].Equals("-"));
        Need(ar.Checks.Rows.Count==8&&Math.Abs(Convert.ToDouble(x["Column / beam"])-590d/320)<1e-10&&x["SCWB selected-case inequality"].ToString()!.StartsWith("Meets"),"ACI nominal SCWB exact opposing capacities and 1.2 demand");
        double K(string h)=>Convert.ToDouble(x[h]);
        // Independent inch-pound conversion: 75 ksi = 517.106797 MPa; 800+950 mm², subtract 200 kN.
        Need(Math.Abs(K("Vu kN")-704.9368947283)<1e-6,"ACI probable tensile/compressive face-force equilibrium");
        Need(Math.Abs(K("Aj mm²")-300000)<1e-8&&Math.Abs(K("Phi Vn kN")-2223.9199699678)<.002,"Independent normalweight joint area and phi Vn");
        Need(ar.Basis.AsEnumerable().Any(r=>r[0].Equals("J exact capture"))&&ar.Checks.AsEnumerable().All(r=>r["Qualification"].ToString()!.StartsWith("NOT CHECKED")),"Actual captured case basis and explicit incomplete code status");
        var badShear=ConnectedAciSmfReview.Build(ai,aj,section,ag,[ac[0] with{NegativeDevelopedTensionArea=3000,PositiveDevelopedTensionArea=3200},..ac.Skip(1)],4000,scope,true);
        Need(badShear.Checks.Rows[0]["Joint shear arithmetic"].ToString()!.StartsWith("Exceeds"),"Independent adverse shear inequality");
        var badCol=ai with{Capacities=ai.Capacities.Select(m=>ai.Roster.Ends.Single(e=>e.Id==m.Member).Kind=="Column"?m with{Positive=100,Negative=100}:m).ToArray()};
        var br=ConnectedAciSmfReview.Build(badCol,aj,section,ag,ac,4000,scope,true);Need(br.Checks.Rows[0]["SCWB selected-case inequality"].ToString()!.StartsWith("Below"),"Independent adverse nominal inequality");
        Reject(()=>ConnectedAciSmfReview.Build(ii,jj,section,ag,ac,4000,scope,true));
        Reject(()=>ConnectedAciSmfReview.Build(ai,aj,section,[ag[0] with{Width=100},..ag.Skip(1)],ac,4000,scope,true));
        Reject(()=>ConnectedAciSmfReview.Build(ai,aj,section,[ag[0] with{LargestBar=36},..ag.Skip(1)],ac,4000,scope,true));
        Reject(()=>ConnectedAciSmfReview.Build(ai,aj,section,[ag[0] with{Depth=1300},..ag.Skip(1)],ac,4000,scope,true));
        Reject(()=>ConnectedAciSmfReview.Build(ai,aj,section,[ag[0] with{ClearExtension=100},..ag.Skip(1)],ac,4000,scope,true));
        Reject(()=>ConnectedAciSmfReview.Build(ai,aj,section,ag,[ac[0] with{BelowCompression=1},..ac.Skip(1)],4000,scope,true));
        Reject(()=>ConnectedAciSmfReview.Build(ai,aj,section,ag,[ac[0] with{NegativeMpr=1},..ac.Skip(1)],4000,scope,true));
        Reject(()=>ConnectedAciSmfReview.Build(ai,aj,section,ag,[ac[0] with{ColumnContribution=2000},..ac.Skip(1)],4000,scope,true));
        Reject(()=>ConnectedAciSmfReview.Build(ai,aj,section,ag,ac.Skip(1).ToArray(),4000,scope,true));
        Reject(()=>ConnectedAciSmfReview.Build(ai,aj,section,ag,ac,4000,scope,false));
        var beamAxial=ai with{Actions=ai.Actions.Select(a=>a.Member==ag[0].Id?a with{P=10}:a).ToArray()};
        Reject(()=>ConnectedAciSmfReview.Build(beamAxial,aj,section,ag,ac,4000,scope,true));
        Console.WriteLine($"PASS {n-aciOld} new bounded ACI selected-case SCWB and joint shear checks.");
        int pmOld=n;
        AciColumnNominalReview.Bar[] reb=[new("A",50,50,800),new("B",450,50,800),new("C",450,550,800),new("D",50,550,800)];
        // Independent hand witness: c=200 mm on Y, a=170 mm, top bars yield and displace block,
        // bottom bars yield in tension. Concrete force centroid at 85 mm; steel at 50 and 550 mm.
        const double psi=0.006894757293168;
        double f=4000*psi,fy=60000*psi;
        double cc=.85*f*500*170/1000,top=1600*(fy-.85*f)/1000,bot=-1600*fy/1000;
        double pHand=cc+top+bot,mHand=(cc*215+top*250-bot*250)/1000;
        var pm=AciColumnNominalReview.Calculate(500,600,reb,4000,pHand,"Y","-",30,40,true);
        Need(Math.Abs(pm.NeutralAxisMm-200)<1e-6&&Math.Abs(pm.AxialKN-pHand)<1e-6&&Math.Abs(pm.MomentKNm-mHand)<1e-6,"Independent yielded-column c=200 axial and moment hand solution");
        var pmr=AciColumnNominalReview.Calculate(500,600,reb,4000,pHand,"Y","+",30,40,true);
        Need(Math.Abs(pmr.MomentKNm-pm.MomentKNm)<1e-7&&Math.Abs(pmr.AxialKN-pm.AxialKN)<1e-7,"Symmetric opposite orientations");
        Need(Math.Abs(pm.PmaxKN-.8*(.85*f*(500*600-3200)+fy*3200)/1000)<1e-7,"Independent tied nominal compression cap");
        // Independent partial overlap: stress-block edge at both near-bar centers, each half disk removed.
        double depth=50/.85,stress=29000000*psi*.003*(1-50/depth);
        double cc2=.85*f*500*50/1000;
        // Near-half disk centroid = 50 - 4r/(3pi). Negative axial not in bounded scope at this state;
        // choose wider concrete strip and smaller distant steel area while keeping required 1% steel.
        AciColumnNominalReview.Bar[] partial=[new("P1",50,50,1500),new("P2",150,50,1500),new("P3",350,50,1500),new("P4",450,50,1500),new("P5",50,550,250),new("P6",450,550,250)];
        double pTop=6000*stress/1000,pBot=-500*fy/1000,disp=.85*f*3000/1000;
        double p2=cc2+pTop+pBot-disp;
        double m2=(cc2*275+pTop*250-pBot*250-disp*(250+4*Math.Sqrt(1500/Math.PI)/(3*Math.PI)))/1000;
        var half=AciColumnNominalReview.Calculate(500,600,partial,4000,p2,"Y","-",25,40,true);
        Need(Math.Abs(half.NeutralAxisMm-depth)<1e-6&&Math.Abs(half.MomentKNm-m2)<1e-6&&half.SteelRows.Where(q=>q.Id.StartsWith("P")&&q.Distance==50).All(q=>Math.Abs(q.ConcreteAreaMm2-750)<1e-5),"Independent half-disk stress-block displacement and first moment");
        Reject(()=>AciColumnNominalReview.Calculate(500,600,reb,4000,pm.PmaxKN,"Y","-",30,40,true));
        Reject(()=>AciColumnNominalReview.Calculate(500,600,reb,4000,-1,"Y","-",30,40,true));
        Reject(()=>AciColumnNominalReview.Calculate(500,600,reb,4000,1000,"X","-",40,40,true));
        Reject(()=>AciColumnNominalReview.Calculate(500,600,[reb[0],reb[1],reb[2],reb[3] with{X=50,Y=50}],4000,1000,"X","-",30,40,true));
        Reject(()=>AciColumnNominalReview.Calculate(500,600,reb.Select(a=>a with{Area=200}).ToArray(),4000,1000,"X","-",30,40,true));
        Reject(()=>AciColumnNominalReview.Calculate(500,600,reb,4000,1000,"X","-",30,40,false));
        var mm=new[]{ai,aj}.SelectMany(c=>c.Roster.Ends.Where(e=>e.Kind=="Column").Select(e=>new AciColumnNominalReview.Material(c.End,e.Id,e.NativeEnd,4000,30,40,"Actual global rectangular section and nominal Grade60 bars"))).ToArray();
        var bb=mm.SelectMany(m=>reb.Select(q=>new AciColumnNominalReview.BarRow(m.End,m.Member,m.NativeEnd,q.Id,q.X,q.Y,q.Area))).ToArray();
        var dd=new[]{ai,aj}.SelectMany(c=>c.Roster.Ends.Where(e=>e.Kind=="Column").SelectMany(e=>new[]{"X","Y"}.Select(axis=>new AciColumnNominalReview.Direction(c.End,e.Id,e.NativeEnd,axis,e.Side=="Above"?"+":"-","Reviewed global compression edge for common rotation")))).ToArray();
        var pre=ai.Capacities.ToArray();
        var transfer=AciColumnNominalReview.Apply(ai,aj,section,mm,bb,dd,true);
        Need(ai.Capacities.SequenceEqual(pre)&&transfer.I.Capacities.Where(x=>ai.Roster.Ends.Single(e=>e.Id==x.Member).Kind=="Beam").SequenceEqual(pre.Where(x=>ai.Roster.Ends.Single(e=>e.Id==x.Member).Kind=="Beam")),"Original capture unchanged; beam capacities unchanged");
        var rr2=ConnectedAciSmfReview.Build(transfer.I,transfer.J,section,ag,ac,4000,scope,true);
        var r2=rr2.Checks.AsEnumerable().Single(z=>z["End"].Equals("I")&&z["Axis"].Equals("X")&&z["Sense"].Equals("+"));
        var sum=transfer.I.Capacities.Where(z=>z.Axis=="X"&&ai.Roster.Ends.Single(e=>e.Id==z.Member).Kind=="Column").Sum(z=>z.Positive);
        Need(Math.Abs(Convert.ToDouble(r2["Nominal column sum kNm"])-sum)<1e-8&&transfer.Basis.AsEnumerable().Any(z=>z[0].ToString()!.Contains("original capture before")),"Actual calculated selected-case SCWB replacement and provenance");
        Reject(()=>AciColumnNominalReview.Apply(ai,aj,section,mm,bb.Skip(1).ToArray(),dd,true));
        Reject(()=>AciColumnNominalReview.Apply(ai,aj,section,mm,bb,[dd[0] with{PositiveCompressionFace=dd[0].PositiveCompressionFace=="+"?"-":"+"},..dd.Skip(1)],true));
        Reject(()=>AciColumnNominalReview.Apply(ai,aj,section,mm,bb,dd,false));
        Console.WriteLine($"PASS {n-pmOld} new ACI rectangular uniaxial nominal column checks.");
        int isOld=n;
        var required=new[]{"X","Y"}.SelectMany(axis=>new[]{"+","-"}.SelectMany(sense=>new[]{"ULS1","ULS2"}.Select(comb=>new ConnectedIsPmEnvelope.RequiredCase(axis,sense,comb,"Reviewed declared factored combination roster")))).ToArray();
        var ir=new[]{ii,jj}.SelectMany(c=>required.Select(q=>
        {
            var low=c.Roster.Ends.Single(e=>e.Side=="Below");var high=c.Roster.Ends.Single(e=>e.Side=="Above");
            double Cap(End e){var m=c.Capacities.Single(x=>x.Member==e.Id&&x.Axis==q.Axis);return q.Sense=="+"?m.Positive:m.Negative;}
            double Pu(End e)=>-c.Actions.Single(x=>x.Member==e.Id).P;
            // Second combination deliberately swaps capacities, preserving exact concurrent sum.
            return new ConnectedIsPmEnvelope.CaseRow(c.End,q.Axis,q.Sense,q.Case,low.Id,high.Id,q.Case=="ULS1"?Pu(low):700,q.Case=="ULS1"?Pu(high):1600,
                q.Case=="ULS1"?Cap(low):Cap(high),q.Case=="ULS1"?Cap(high):Cap(low),c.Roster.SavedHash,"Reviewed original axial result","Independent design P-M diagram evaluated at signed combination axial actions");
        })).ToArray();
        string ib="Reviewed original IS 13920 adopted example basis; project edition to verify";
        var iv=ConnectedIsPmEnvelope.Build(ii,jj,required,ir,1.4,ib,true);
        Need(iv.Cases.Rows.Count==16&&iv.Governing.Rows.Count==16,"Two cases at all 2x2x2 joint rotations, all tied governing rows retained");
        var ix=iv.Governing.AsEnumerable().Where(q=>q["End"].Equals("I")&&q["Axis"].Equals("X")&&q["Sense"].Equals("+")).ToArray();
        Need(ix.Length==2&&ix.All(q=>Math.Abs(Convert.ToDouble(q["Minimum concurrent ratio"])-580d/230)<1e-10)&&ix.Select(q=>q["Below Pu signed kN"]).Distinct().Count()==2,"No cross-case axial/MR mixing; independent paired 580/230 ratio");
        int badIndex=Array.FindIndex(ir,r=>r.End=="J"&&r.Axis=="X"&&r.Sense=="-"&&r.Case=="ULS2");
        var adverse=ir.ToArray();adverse[badIndex]=adverse[badIndex] with{BelowMr=100,AboveMr=100};
        var failIs=ConnectedIsPmEnvelope.Build(ii,jj,required,adverse,1.4,ib,true);
        var governingIs=failIs.Governing.AsEnumerable().Single(q=>q["End"].Equals("J")&&q["Axis"].Equals("X")&&q["Sense"].Equals("-"));
        Need(governingIs["Governing case (ties retained)"].Equals("ULS2")&&Math.Abs(Convert.ToDouble(governingIs["Minimum concurrent ratio"])-200d/320)<1e-10&&governingIs["Arithmetic"].ToString()!.StartsWith("Below"),"Adverse actual combination governs rather than a favorable selected case");
        Need(failIs.Basis.AsEnumerable().Any(q=>q[0].Equals("I exact original capture"))&&failIs.Cases.AsEnumerable().All(q=>q["Qualification"].ToString()!.StartsWith("NOT CHECKED")),"Source provenance, no overall code qualification");
        Reject(()=>ConnectedIsPmEnvelope.Build(ii,jj,required,ir.Skip(1).ToArray(),1.4,ib,true));
        Reject(()=>ConnectedIsPmEnvelope.Build(ii,jj,required,[ir[0],..ir.Skip(2),ir[0]],1.4,ib,true));
        Reject(()=>ConnectedIsPmEnvelope.Build(ii,jj,required,[ir[0] with{ModelHash=new string('B',64)},..ir.Skip(1)],1.4,ib,true));
        Reject(()=>ConnectedIsPmEnvelope.Build(ii,jj,required,[ir[0] with{BelowPu=1},..ir.Skip(1)],1.4,ib,true));
        Reject(()=>ConnectedIsPmEnvelope.Build(ii,jj,required,[ir[0] with{BelowMr=1},..ir.Skip(1)],1.4,ib,true));
        Reject(()=>ConnectedIsPmEnvelope.Build(ii,jj,required,[ir[0] with{Below="Unknown"},..ir.Skip(1)],1.4,ib,true));
        Reject(()=>ConnectedIsPmEnvelope.Build(ii,jj,required,[ir[0] with{PmEvidence=""},..ir.Skip(1)],1.4,ib,true));
        Reject(()=>ConnectedIsPmEnvelope.Build(ii,jj,required,ir,1.2,ib,true));
        Reject(()=>ConnectedIsPmEnvelope.Build(ii,jj,required,ir,1.4,ib,false));
        Reject(()=>ConnectedIsPmEnvelope.Build(i,j,required,ir,1.4,ib,true));
        Console.WriteLine($"PASS {n-isOld} new IS reviewed complete-combination P-M ledger checks.");



        Console.WriteLine($"PASS {n} fresh two-joint confinement evidence checks.");
    }
}
