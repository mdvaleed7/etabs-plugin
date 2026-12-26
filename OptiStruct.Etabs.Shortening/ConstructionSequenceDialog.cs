using System.ComponentModel;
using System.Globalization;

namespace CSiNET8PluginExample1;

internal sealed class ConstructionSequenceDialog : Form
{
    private sealed class Inputs
    {
        [Category("Timing"),Description("Days between starts of successive storeys.")]
        public int StoreyCycle { get; set; }=7;
        [Category("Timing"),Description("Days from vertical to horizontal addition. Zero adds the whole storey together.")]
        public int VerticalLead { get; set; }=3;
        [Category("Finishes"),Description("After completion, Follow frame, or Batches.")]
        public string FinishMode { get; set; }="After completion";
        [Category("Finishes")] public int LagStoreys { get; set; }=0;
        [Category("Finishes")] public int BatchStoreys { get; set; }=3;
        [Category("Finishes"),Description("Days after completion of the frame, used for After completion.")]
        public int FinishDelay { get; set; }=30;
        [Category("Occupancy"),Description("Days after the last finish application.")]
        public int OccupancyDelay { get; set; }=30;
        [Category("Occupancy")] public double SustainedLiveFraction { get; set; }=0.25;
        [Category("Material")] public int AgeAtAddition { get; set; }=7;
        [Category("Loads")] public string DeadPattern { get; set; }="DEAD";
        [Category("Loads")] public string FinishPattern { get; set; }="SDL";
        [Category("Loads")] public string LivePattern { get; set; }="LIVE";
        [Category("Timing"),Description("Absolute days from the start, separated by commas.")]
        public string Checkpoints { get; set; }="365,3650";
    }
    private readonly Inputs inputs=new();
    internal ConstructionSequence.Settings Settings { get; private set; }=null!;
    internal ConstructionSequenceDialog()
    {
        Text="Generate construction sequence";Size=new(490,610);StartPosition=FormStartPosition.CenterParent;
        var properties=new PropertyGrid{Dock=DockStyle.Fill,SelectedObject=inputs,HelpVisible=true};
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8)};
        var ok=new Button{Text="Generate for review",AutoSize=true};var cancel=new Button{Text="Cancel",DialogResult=DialogResult.Cancel};
        ok.Click+=(_,_)=>
        {
            try
            {
                int[] days=inputs.Checkpoints.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                    .Select(x=>int.Parse(x,CultureInfo.InvariantCulture)).ToArray();
                var s=new ConstructionSequence.Settings(inputs.StoreyCycle,inputs.VerticalLead,inputs.LagStoreys,
                    inputs.BatchStoreys,inputs.FinishDelay,inputs.OccupancyDelay,inputs.SustainedLiveFraction,
                    inputs.AgeAtAddition,inputs.FinishMode,inputs.DeadPattern.Trim(),inputs.FinishPattern.Trim(),
                    inputs.LivePattern.Trim(),days);
                ConstructionSequence.Build(["Validation"],"CHECK",s);
                Settings=s;DialogResult=DialogResult.OK;
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,"Check settings",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        };
        bottom.Controls.AddRange([ok,cancel]);Controls.AddRange([properties,bottom]);CancelButton=cancel;
    }
}
