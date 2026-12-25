using System.Text;
using static CSiNET8PluginExample1.CadUnderlay;
internal static class CadChecks
{
    public static void Run()
    {
        int n=0;void Need(bool v,string label){if(!v)throw new Exception(label);n++;}
        void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected CAD rejection");}
        byte[] Dxf(string body,string unit="4")=>Encoding.UTF8.GetBytes("0\nSECTION\n2\nHEADER\n9\n$INSUNITS\n70\n"+unit+"\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n"+body+"0\nENDSEC\n0\nEOF\n");
        string line="0\nLINE\n8\nA\n10\n0\n20\n0\n11\n1000\n21\n0\n";
        string poly="0\nLWPOLYLINE\n8\nA\n90\n3\n70\n1\n10\n0\n20\n0\n10\n1000\n20\n0\n10\n0\n20\n1000\n";
        var layers=new HashSet<string>{"A"};
        var drawing=Read(Dxf(line+poly),"test.dxf",layers);
        Need(drawing.Lines.Count==4&&drawing.DeclaredUnits==4&&drawing.Sha256.Length==64,"LINE + closed polyline read");
        Point[] model=[new(100,200),new(100,1200),new(-900,200),new(-800,200)];
        Control a=new(new(0,0),model[0]),b=new(new(1000,0),model[1]),w=new(new(0,1000),model[2]);
        var result=Align(drawing,3000,1,1,a,b,w,model);
        Need(result.ErrorMm<1e-7&&result.Lines[0].A==model[0]&&result.Lines[0].B==model[1]&&result.Lines[2].B==model[2],"Independent 90 degree rotation + translation");
        Need(result.LevelMm==3000&&result.Basis.Contains(drawing.Sha256)&&result.Basis.Contains("independent witness"),"exact level and provenance");
        Reject(()=>Align(drawing,3000,1000,1,a,b,w,model));
        Reject(()=>Align(drawing,3000,1,1,a,b,new(w.Cad,model[3]),model));
        Reject(()=>Align(drawing,3000,1,1,a,b,b,model));
        Reject(()=>Align(drawing,3000,1,1,a,b,new(w.Cad,new(23,45)),model));
        Reject(()=>Read(Dxf(poly.Replace("90\n3","90\n4")),"bad.dxf",layers));
        Reject(()=>Read(Dxf(poly.Replace("70\n1","70\n1\n42\n0.5")),"arc.dxf",layers));
        Reject(()=>Read(Dxf(line+"0\nCIRCLE\n8\nA\n"),"circle.dxf",layers));
        Need(Read(Dxf(line+"0\nCIRCLE\n8\nB\n"),"other.dxf",layers).Lines.Count==1,"unselected unsupported layer excluded explicitly");
        Reject(()=>Read(Dxf(line),"missing.dxf",new HashSet<string>{"X"}));
        Reject(()=>Read(Dxf(line.Replace("21\n0","21\n0\n230\n-1")),"reverse.dxf",layers));
        Reject(()=>Read(Dxf(line.Replace("21\n0","21\n0\n30\n1")),"z.dxf",layers));
        Reject(()=>Read(Encoding.UTF8.GetBytes("0\nEOF\n"),"bad.dxf",layers));
        Console.WriteLine($"PASS {n} fresh CAD underlay checks.");
    }
}
