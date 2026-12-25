using static CSiNET8PluginExample1.SlabNativeStripReview;
using System.Text.Json;
internal static class SlabNativeStripChecks
{
 internal static void Run()
 {
   int n=0;void Need(bool b,string m){if(!b)throw new Exception(m);n++;}
   void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected native slab review rejection");}
   var strip=new[]{"S1"};OutputState[] states=[new("Case","D",4,true),new("Combination","T",null,true),new("Combination","B",null,false),new("Combination","V",null,true)];
   var row=new Row("L2","S1",0,4,"T",-80,1000,500,"B",20,600,450,5,"V",-10,300,"NATIVE REPORTED",1,2,"A");
   StripGeometry[] geo=[new("S1",2,"id-1",[new("P1",0,0,3,1,2,1,2,false),new("P2",5,0,3,1,2,1,2,false)])];
   ValidateGeometry(strip,geo);n++;
   var rows=Validate(strip,states,[row,row with{StationRaw=1}]);
   Need(rows[0].FTopCombo=="T"&&rows[0].FBotCombo=="B"&&rows[0].VCombo=="V","Separate governing labels retained");
   Need(rows[0].FTopMomentRaw==-80&&rows[0].VForceRaw==-10&&rows[0].AxialForceRaw==5,"Signed native raw data");
   Need(rows[0].NativeStatus=="NATIVE REPORTED"&&rows[0].FTopAreaRaw==1000&&rows[0].FTopAMinRaw==500,"Raw status and required versus minimum values");
   using var json=JsonDocument.Parse(WriteJson(new("source","time",strip,geo,states,rows,Limits)));
   Need(json.RootElement.GetProperty("Scope").GetString()!.Contains("NOT CHECKED")&&json.RootElement.GetProperty("Geometry")[0].GetProperty("Points")[1].GetProperty("GlobalXRaw").GetDouble()==5,"Frozen export preserves geometry and scope");
   Need(json.RootElement.GetProperty("OutputSelection")[2].GetProperty("Selected").GetBoolean()==false,"Selection not misrepresented as design output choice");
   Reject(()=>Validate([],states,[row]));Reject(()=>Validate(["S1","S1"],states,[row]));Reject(()=>Validate(strip,states,[]));
   Reject(()=>Validate(strip,states,[row with{Strip="missing"}]));Reject(()=>Validate(strip,states,[row with{FTopMomentRaw=double.NaN}]));Reject(()=>Validate(strip,states,[row with{ConcWidthRaw=0}]));
   Reject(()=>Validate(strip,states,[row,row]));Reject(()=>Validate(strip,states,[row with{NativeStatus=""}]));Reject(()=>Validate(strip,[..states,states[0]],[row]));
   Reject(()=>ValidateGeometry(strip,[]));Reject(()=>ValidateGeometry(strip,[geo[0] with{Points=[geo[0].Points[0]]}]));
   Reject(()=>ValidateGeometry(strip,[geo[0] with{Points=[geo[0].Points[0] with{GlobalXRaw=double.PositiveInfinity},geo[0].Points[1]]}]));
   Console.WriteLine($"PASS {n} slab native raw result/geometry guard checks.");
 }
}
