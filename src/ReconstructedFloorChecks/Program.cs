using static CSiNET8PluginExample1.FloorAreaGeometry;
int n=0;void Need(bool ok,string label){if(!ok)throw new Exception(label);n++;}
void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected rejection");}
bool Near(double a,double b)=>Math.Abs(a-b)<1e-7;
Polygon Rect(string id,bool opening,double x,double y,double w,double h)=>new(id,opening,[new(x,y),new(x+w,y),new(x+w,y+h),new(x,y+h)]);
var f=Floor([Rect("F1",false,0,0,5,5),Rect("F2",false,3,0,5,5),Rect("O",true,1,1,2,2)]);
Need(Near(f.Solid,40)&&Near(f.RawSolid,50)&&Near(f.Overlap,10)&&Near(f.Openings,4)&&Near(f.NetArea,36),"Independent overlapping rectangles, union less opening");
var h=Floor([Rect("F",false,0,0,10,10),Rect("O1",true,1,1,3,3),Rect("O2",true,2,1,3,3)]);
Need(Near(h.Openings,12)&&Near(h.NetArea,88),"Overlapping openings only subtracted once");
Polygon diamond=new("D",false,[new(0,2),new(2,0),new(4,2),new(2,4)]);
Need(Near(Floor([diamond]).NetArea,8),"Rotated diamond");
Polygon triangle1=new("T1",false,[new(0,0),new(4,0),new(0,4)]),triangle2=new("T2",false,[new(0,0),new(4,0),new(4,4)]);
Need(Near(Floor([triangle1,triangle2]).NetArea,12),"Crossing edges: two triangles union 12");
Polygon concave=new("L",false,[new(0,0),new(10,0),new(10,5),new(5,5),new(5,10),new(0,10)]);
Need(Near(Floor([concave]).NetArea,75),"Concave L footprint");
Need(Near(Floor([Rect("F",false,0,0,10,10),new Polygon("TriHole",true,[new(1,1),new(2,1),new(1,1.5)])]).NetArea,99.75),"Triangular opening");
Need(Near(Floor([Rect("A",false,100000,100000,4,4),Rect("B",false,100004,100000,4,4)]).NetArea,32),"Translated touching polygons");
Reject(()=>Floor([Rect("A",false,0,0,5,5),Rect("O",true,4,4,2,2)]));
Reject(()=>Floor([Rect("O",true,0,0,2,2)]));
Reject(()=>Floor([new Polygon("bow",false,[new(0,0),new(4,4),new(0,4),new(4,0)])]));
Reject(()=>Floor([Rect("Duplicate",false,0,0,2,2),Rect("duplicate",false,0,0,2,2)]));
var cross=Walls([new("W1",-2,0,4,0,1),new("W2",0,-2,0,4,1)]);
Need(Near(cross.Raw,8)&&Near(cross.Union,7)&&Near(cross.Overlap,1),"Independent crossed centered strips physical union");
Need(cross.Rows.All(r=>Near(r.Owned,3.5))&&Near(cross.Rows.Sum(r=>r.X),3.5)&&Near(cross.Rows.Sum(r=>r.Y),3.5),"Equal local overlap ownership, separate projected X/Y");
var triple=Walls([new("W1",0,0,4,0,1),new("W2",0,0,4,0,1),new("W3",0,0,4,0,1)]);
Need(Near(triple.Raw,12)&&Near(triple.Union,4)&&Near(triple.Overlap,8)&&triple.Rows.All(r=>Near(r.Owned,4d/3)),"Triplicate strip allocation");
var diagonal=Walls([new("D",0,0,3,4,.2)]);
Need(Near(diagonal.Union,1)&&Near(diagonal.Rows[0].X,.36)&&Near(diagonal.Rows[0].Y,.64),"Independent diagonal cos²/sin²");
Need(Walls([]).Union==0,"Empty included wall roster");
Reject(()=>Walls([new("Bad",0,0,0,0,.2)]));
Console.WriteLine($"PASS {n} fresh floor footprint and wall centering checks.");

CadChecks.Run();
DriftChecks.Run();
ShearChecks.Run();
NamedMassChecks.Run();
SpectrumChecks.Run();
PrincipalChecks.Run();
SpectrumApplyChecks.RunChecks();
StagedChecks.Run();
StagedAssignmentChecks.Run();

RecoveryMergeChecks.Run();
EvidenceMeshExportChecks.Run();
StagedElasticApplyChecks.Run();

IsStiffnessChecks.Run();

IsBackstayChecks.Run();

IsTallStabilityChecks.Run();
SlabMatChecks.Run();
SlabCantileverChecks.Run();
FlatSlabStripChecks.Run();
SlabOpeningChecks.Run();

SlabNativeStripChecks.Run();
