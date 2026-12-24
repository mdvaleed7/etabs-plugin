using System.Data;
namespace ETABSv1
{
    public partial class cSapModel
    {
        public bool LoadSetTablesFail;
        public readonly List<(string Area,string Set)> LoadSetAssignments = [];
        public readonly List<(string Set,string Pattern,string Value)> LoadSetDefinitions = [];
        public string LoadSetUnit = "N/mm2";
    }
}
namespace CSiNET8PluginExample1
{
    // Smoke fixture for the production table adapter. Native table reader remains compiled/tested in Windows plugin.
    internal static class ModelTablesTab
    {
        internal static DataTable Read(ETABSv1.cSapModel model, string key)
        {
            if (model.LoadSetTablesFail) throw new InvalidOperationException("Fixture display table unavailable.");
            var table = new DataTable(key);
            void Field(string field,string unit="") { var c=table.Columns.Add(field); c.ExtendedProperties["key"]=field;c.ExtendedProperties["unit"]=unit; }
            if (key==DiagramLoadSets.AssignmentTable)
            {
                Field("Story");Field("Label");Field("UniqueName");Field("LoadSet");
                foreach(var row in model.LoadSetAssignments)table.Rows.Add("Roof",row.Area,row.Area,row.Set);
            }
            else if (key==DiagramLoadSets.DefinitionTable)
            {
                Field("Name");Field("LoadPattern");Field("LoadValue",model.LoadSetUnit);Field("GUID");
                foreach(var row in model.LoadSetDefinitions)table.Rows.Add(row.Set,row.Pattern,row.Value,"fixture-guid");
            }
            else throw new InvalidOperationException("Unexpected fixture table.");
            return table;
        }
    }
}