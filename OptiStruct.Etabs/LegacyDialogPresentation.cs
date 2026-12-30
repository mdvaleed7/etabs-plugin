using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CSiNET8PluginExample1;

internal static class LegacyDialogPresentation
{
    private sealed class NativeOwner(IntPtr handle) : IWin32Window { public IntPtr Handle => handle; }
    /// <summary>One look for every tool: windows that never got the theme receive it here.</summary>
    internal static void Prepare(Form dialog, bool dark)
    {
        if (dark && (dialog is SetupReviewForm || dialog is TallBoundStudyForm || dialog is MemberSelectionReleasesForm))
            DarkReview(dialog);
        else if (dialog.BackColor == SystemColors.Control) UiTheme.Apply(dialog);
        UiTheme.Polish(dialog);
    }
    internal static DialogResult Show(Form dialog, IntPtr owner, bool dark)
    {
        Prepare(dialog, dark);
        dialog.StartPosition = FormStartPosition.Manual;
        void Fit()
        {
            var screen = owner != IntPtr.Zero ? Screen.FromHandle(owner) : Screen.FromControl(dialog);
            Rectangle work = screen.WorkingArea;
            Rectangle anchor = work;
            if (owner != IntPtr.Zero && GetWindowRect(owner, out var r))
                anchor = Rectangle.FromLTRB(r.left,r.top,r.right,r.bottom);
            int dpi = Math.Max(96, dialog.DeviceDpi);
            var desired = new NativeWindowFit.Bounds(anchor.Left + (anchor.Width-dialog.Width)/2, anchor.Top + (anchor.Height-dialog.Height)/2,
                anchor.Left + (anchor.Width-dialog.Width)/2+dialog.Width, anchor.Top + (anchor.Height-dialog.Height)/2+dialog.Height);
            var fitted = NativeWindowFit.Fit(desired, new(work.Left,work.Top,work.Right,work.Bottom),(uint)dpi);
            dialog.MinimumSize = new Size(Math.Min(dialog.MinimumSize.Width,fitted.Width),Math.Min(dialog.MinimumSize.Height,fitted.Height));
            dialog.Bounds = Rectangle.FromLTRB(fitted.left,fitted.top,fitted.right,fitted.bottom);
        }
        Fit(); dialog.Shown += (_, _) => Fit();
        return owner == IntPtr.Zero ? dialog.ShowDialog() : dialog.ShowDialog(new NativeOwner(owner));
    }
    internal static bool IsDark(Form form) => form.BackColor == Color.FromArgb(18,25,35);
    internal static void DarkReview(Form form)
    {
        Color canvas = Color.FromArgb(18,25,35), surface = Color.FromArgb(32,41,54), text = Color.FromArgb(244,247,252),
              muted=Color.FromArgb(190,202,218), input=Color.FromArgb(23,33,46), edge=Color.FromArgb(76,94,116), active=Color.FromArgb(65,90,130);
        form.BackColor=canvas; form.ForeColor=text;
        void Walk(Control parent)
        {
            foreach(Control c in parent.Controls)
            {
                if (c is DataGridView grid)
                {
                    // Stock WinForms grids are deliberately light, even in dark review mode.
                    // Explicit foreground/background pairs prevent host styling from creating white-on-white.
                    Color paper=Color.FromArgb(249,250,252), stripe=Color.FromArgb(229,237,247), ink=Color.FromArgb(23,32,43), selected=Color.FromArgb(192,218,250);
                    DataGridViewCellStyle Pair(DataGridViewCellStyle original,Color background)
                    { var st = new DataGridViewCellStyle(original); st.BackColor=background; st.ForeColor=ink; st.SelectionBackColor=selected; st.SelectionForeColor=ink; return st; }
                    grid.BackgroundColor=surface; grid.GridColor=edge;
                    grid.EnableHeadersVisualStyles=false;
                    grid.ColumnHeadersDefaultCellStyle=Pair(grid.ColumnHeadersDefaultCellStyle,stripe); grid.RowHeadersDefaultCellStyle=Pair(grid.RowHeadersDefaultCellStyle,stripe);
                    grid.DefaultCellStyle=Pair(grid.DefaultCellStyle,paper); grid.RowsDefaultCellStyle=Pair(grid.RowsDefaultCellStyle,paper); grid.AlternatingRowsDefaultCellStyle=Pair(grid.AlternatingRowsDefaultCellStyle,stripe);
                    // Preserve specific cell formats and semantic labels, but never white text on neutral native backgrounds.
                    foreach(DataGridViewColumn column in grid.Columns) column.DefaultCellStyle=Pair(column.DefaultCellStyle,paper);
                    grid.CellFormatting -= EnsureGridContrast;
                    grid.CellFormatting += EnsureGridContrast;
                }
                else if(c is Button b)
                {
                    b.FlatStyle=FlatStyle.Flat;b.UseVisualStyleBackColor=false;b.BackColor=surface;b.ForeColor=text;b.FlatAppearance.BorderColor=edge;b.FlatAppearance.MouseOverBackColor=active;b.FlatAppearance.MouseDownBackColor=edge;
                }
                else if(c is TextBoxBase || c is NumericUpDown || c is ComboBox)
                { c.BackColor=Color.FromArgb(249,250,252);c.ForeColor=Color.FromArgb(23,32,43); }
                else if(c is CheckBox box) { box.UseVisualStyleBackColor=false; box.BackColor=Color.FromArgb(249,250,252);box.ForeColor=Color.FromArgb(23,32,43); }
                else if(c is Panel || c is GroupBox || c is Label)
                { c.BackColor=canvas;c.ForeColor=c is Label ? muted : text; }
                if(c.HasChildren) Walk(c);
            }
        }
        Walk(form);
    }
    private static void EnsureGridContrast(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.CellStyle == null) return;
        e.CellStyle.BackColor = Color.FromArgb(249,250,252);
        if (e.RowIndex >= 0 && e.RowIndex % 2 != 0) e.CellStyle.BackColor=Color.FromArgb(229,237,247);
        e.CellStyle.ForeColor=Color.FromArgb(23,32,43);
        e.CellStyle.SelectionBackColor=Color.FromArgb(192,218,250);
        e.CellStyle.SelectionForeColor=Color.FromArgb(23,32,43);
    }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd,out NativeWindowFit.Bounds bounds);
}
