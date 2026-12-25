using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.ConnectedJointReview;
internal static class ConnectedJointChecks
{
    internal static void Run()
    {
        int count=0;
        void Need(bool ok,string text){if(!ok)throw new Exception(text);count++;}
        void Reject(Action work){try{work();throw new Exception("Expected joint hold");}catch(InvalidDataException){count++;}}
        Point p=new("J",100,200,3000);
        End E(string id,string kind,string end, double dx,double dy,double dz)=>new(id,id,"L1","S1",kind,end,p,new(id+"-other",p.X+dx,p.Y+dy,p.Z+dz));
        Roster r=new("Model<&>.edb","kN_m_C",new string('A',64),"J","J1","L1",[
            E("B1","Beam","I",4000,0,0),E("B2","Beam","J",-4500,0,0),E("B3","Beam","I",0,3500,0),
            E("C1","Column","I",0,0,3000),E("C2","Column","J",0,0,-3000)],[new(5,"Slab",2)]);
        Capacity[] c=[new("B1","I","X",100,120,"B1 source"),new("B2","J","X",130,140,"B2 source"),new("B3","I","Y",200,170,"B3 source"),
            new("C1","I","X",200,220,"C1 X"),new("C1","I","Y",250,260,"C1 Y"),new("C2","J","X",190,200,"C2 X"),new("C2","J","Y",240,230,"C2 Y")];
        Result R(Roster rr,Capacity[] cc,string terminal="",bool verified=true)=>Build(rr,cc,1.5,"Reviewed target","Frame only; slab excluded",terminal,verified);
        var result=R(r,c);var a=result.Summary.Rows;
        Need(a.Count==4,"Two axes, two senses");
        Need(Convert.ToDouble(a[0]["Beam sum kNm"])==230&&Convert.ToDouble(a[0]["Column sum kNm"])==390,"Independent opposing X sums");
        Need(Math.Abs(Convert.ToDouble(a[0]["Column / beam"])-390d/230)<1e-12,"Independent X plus ratio");
        Need(Convert.ToDouble(a[1]["Beam sum kNm"])==260&&Convert.ToDouble(a[1]["Column sum kNm"])==420,"Independent X minus sums");
        Need(a[2].IsNull("Beam negative side kNm")&&Convert.ToDouble(a[2]["Beam sum kNm"])==200,"One-sided Y not doubled");
        Need(Math.Abs(Convert.ToDouble(a[3]["Column / beam"])-490d/170)<1e-12,"Independent Y negative ratio");
        Need(result.Geometry.Rows.Count==6&&result.CapacityRows.Rows.Count==7,"Scope and capacity roster preserved");
        Need(Html(result).Contains("Model&lt;&amp;&gt;.edb")&&Html(result).Contains("NOT CHECKED"),"Escaped provenance and held design");
        Reject(()=>R(r,c.Skip(1).ToArray()));Reject(()=>R(r,[..c,c[0]]));
        Reject(()=>R(r,[c[0] with{Evidence=""},..c.Skip(1)]));Reject(()=>R(r,[c[0] with{Positive=-1},..c.Skip(1)]));
        Reject(()=>R(r,[c[0] with{Positive=double.MaxValue},c[1] with{Positive=double.MaxValue},..c.Skip(2)]));
        Reject(()=>R(r,c.Select(x=>x.Axis=="X"&&x.Member.StartsWith("B")?x with{Positive=double.Epsilon}:x).ToArray()));
        Reject(()=>R(r,c,verified:false));Reject(()=>R(r with{Others=[new(7,"Link",1)]},c));
        Reject(()=>R(r with{Ends=[E("B1","Beam","I",2000,2000,0),..r.Ends.Skip(1)]},c));
        var one=r with{Ends=r.Ends.Where(x=>x.Id!="C2").ToArray()};var onec=c.Where(x=>x.Member!="C2").ToArray();
        Reject(()=>R(one,onec));var or=R(one,onec,"Reviewed top/terminal condition");
        Need(Convert.ToDouble(or.Summary.Rows[0]["Column sum kNm"])==200&&or.Summary.Rows[0].IsNull("Column below kNm"),"Single column cannot double");
        var nore=r with{Ends=r.Ends.Where(x=>x.Id!="B3").ToArray()};var noc=c.Where(x=>x.Member!="B3").ToArray();
        Need(R(nore,noc).Summary.Rows[2].IsNull("Column / beam"),"Missing aligned beam ratio held");
        ActionRow[] rows=r.Ends.Select(e=>new ActionRow(e.Id,e.NativeEnd,"Static","Single Value",0,e.Station,-10,2,-3,4,-5,6)).ToArray();
        var action=ActionTable(r,"Static",rows);
        Need(action.Rows.Count==5&&Convert.ToDouble(action.Rows[1]["Station from I mm"])==4500&&Convert.ToDouble(action.Rows[0]["M2 kNm"])==-5,"Original signed action and reversed J station");
        Reject(()=>ActionTable(r,"Static",[rows[0] with{Case="Other"},..rows.Skip(1)]));
        Reject(()=>ActionTable(r,"Static",[rows[0] with{Step=1},..rows.Skip(1)]));
        Reject(()=>ActionTable(r,"Static",[rows[0] with{StepType="Max"},..rows.Skip(1)]));
        Reject(()=>ActionTable(r,"Static",[rows[0] with{Station=1},..rows.Skip(1)]));
        Reject(()=>ActionTable(r,"Static",[rows[0] with{M3=double.NaN},..rows.Skip(1)]));
        Reject(()=>ActionTable(r,"Static",rows.Skip(1).ToArray()));
        Need(Build(r,c,1.5,"Target","Scope","",true,action).Actions?.Rows.Count==5,"Separate local action table preserved");
        Console.WriteLine($"PASS {count} fresh connected joint evidence checks.");
    }
}
