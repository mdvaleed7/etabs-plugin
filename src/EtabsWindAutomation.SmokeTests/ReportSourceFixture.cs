namespace ETABSv1;
// Fixture-only provenance methods; deliberately not a live/production ETABS identity.
public partial class cSapModel
{
    public string GetModelFilename(bool fullPath) => "";
    public int GetVersion(ref string version,ref double number)
    { version="SYNTHETIC TEST FIXTURE - NOT ETABS"; number=0; return 0; }
}
