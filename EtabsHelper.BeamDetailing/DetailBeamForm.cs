using System.Data;
using System.Drawing.Drawing2D;
using System.Globalization;
using static CSiNET8PluginExample1.DetailEngine;

namespace CSiNET8PluginExample1;

internal sealed class DetailBeamForm : Form
{
    private readonly Options _input = new();
    private readonly DataTable _schedule;
    private readonly DataGridView _grid = new()
    {
        ReadOnly = true, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false, Dock = DockStyle.Fill, RowHeadersVisible = false,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
    };
    private readonly Dictionary<string, (BeamInput Beam, Trial Trial)> _drawings = [];
    private readonly string[] _line;
    private readonly Dictionary<string,MixedBeamBbsReview.MemberSheet> _mixed=[];
    private readonly PictureBox _canvas = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly Label _notice = new() { Dock = DockStyle.Top, Height = 50, ForeColor = Color.Maroon, Padding = new(6) };
    private readonly CheckBox _axon = new() { AutoSize = true, Text = "3D cage", Margin = new(15, 8, 0, 0) };

    internal DetailBeamForm(string story, List<BeamInput> items, Dictionary<string, string> failed, bool continuous = false,string? modelReference=null,BeamDrawingPackage.Plan? package=null)
    {
        _line = continuous ? items.Select(b => b.Mark).ToArray() : [];
        Text = $"Beam reinforcement trials • {story}";
        Size = new(1320, 800);
        MinimumSize = new(980, 640);
        StartPosition = FormStartPosition.CenterParent;
        _schedule = new DataTable($"{story} • {(continuous ? "Shared line cage" : "Separate beam trials")} in mm • No anchorage, curtailment or torsion design");
        foreach (string column in new[] { "Beam", "Region", "Top trial", "Bottom trial", "Links", "Review", "B", "D", "Length",
            "Top required mm²", "Top trial mm²", "Bottom required mm²", "Bottom trial mm²", "Shear required mm²/m",
            "Shear trial mm²/m", "Torsion L mm²", "Torsion T mm²/m", "Top combo", "Top at mm", "Bottom combo",
            "Bottom at mm", "Shear combo", "Shear at mm", "Line order", "Drawn from", "Side bars per face",
            "Side mm² per face", "Link spaces", "Drawn pitch mm", "End of zone mm from I" }) _schedule.Columns.Add(column);
        var props = new PropertyGrid { ToolbarVisible = false, Dock = DockStyle.Left, Width = 295, SelectedObject = _input };
        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new(5) };
        var split = new SplitContainer { Orientation = Orientation.Horizontal, Dock = DockStyle.Fill,
            Height = 630, SplitterDistance = 322 };
        split.Panel1.Controls.Add(_canvas);
        split.Panel2.Controls.Add(_grid);
        _grid.DataSource = _schedule;
        _grid.SelectionChanged += (_, _) => _canvas.Invalidate();
        _canvas.Resize += (_, _) => _canvas.Invalidate();
        _canvas.Paint += (_, e) => PaintTrial(e.Graphics);
        _axon.CheckedChanged += (_, _) => _canvas.Invalidate();
        Controls.AddRange([split, props, _notice, tools]);
        void Button(string text, Action action)
        {
            var b = new Button { Text = text, AutoSize = true };
            b.Click += (_, _) =>
            {
                try { action(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
            };
            tools.Controls.Add(b);
        }
        void Clear()
        {
            _drawings.Clear();_mixed.Clear();
            _schedule.Clear();
            _canvas.Invalidate();
            _notice.Text = "Inputs changed. Recalculate to refresh the schedule and drawings.";
        }
        void Recalculate()
        {
            Clear();
            _input.Validate();
            var errors = new Dictionary<string, string>(failed);
            Trial[]? shared = null;
            if (continuous)
            {
                try { shared = DraftLine(items, _input); }
                catch (InvalidDataException ex)
                {
                    _notice.Text = $"Line unavailable • {ex.Message}";
                    foreach(var member in items)_schedule.Rows.Add(member.Mark,"Unavailable","","","",ex.Message);
                    return;
                }
            }
            for (int k = 0; k < items.Count; k++)
            {
                var beam = items[k];
                try
                {
                    var trial = shared?[k] ?? Draft(beam, _input);
                    _drawings.Add(beam.Mark, (beam, trial));
                    for (int i = 0; i < trial.Zones.Length; i++)
                    {
                        var z = trial.Zones[i];
                        string LayoutText(Face f) => $"{f.Through}" + (f.Extra[i].N == 0 ? "" : $" + {f.Extra[i]}");
                        string F(double x) => x.ToString("0.###", CultureInfo.InvariantCulture);
                        _schedule.Rows.Add(beam.Mark, z.Name, LayoutText(trial.Top), LayoutText(trial.Bottom),
                            $"{trial.Legs}L T{trial.Link} @ {trial.Pitch[i]}", trial.Notice,
                            F(beam.Width), F(beam.Depth), F(beam.Length), F(z.Top.Top), F(trial.Top.Provided(i)),
                            F(z.Bottom.Bottom), F(trial.Bottom.Provided(i)), F(z.Shear.Shear), F(trial.ProvidedShear(i)),
                            F(z.TorsionL), F(z.TorsionT), z.Top.TopCase, F(z.Top.X), z.Bottom.BottomCase, F(z.Bottom.X),
                            z.Shear.ShearCase, F(z.Shear.X), continuous ? k + 1 : null, beam.Reversed ? "J" : "I",
                            trial.Side, F(trial.Side.Provided), trial.Spaces(i), F(trial.LinkStep(i)), F(z.End));
                    }
                }
                catch (InvalidDataException ex) { errors[beam.Mark] = ex.Message; }
            }
            foreach (var pair in errors) _schedule.Rows.Add(pair.Key, "Unavailable", "", "", "", pair.Value);
            foreach (DataGridViewRow row in _grid.Rows)
                if (!_drawings.ContainsKey((string)row.Cells[0].Value)) row.DefaultCellStyle.BackColor = Color.MistyRose;
            string basis = continuous ? "Shared through bars. Check supports, offsets, local axes and continuity." : "Separate trials.";
            _notice.Text = $"{_drawings.Count} trials, {errors.Count} unavailable. {basis} Quarter / half / quarter envelopes measured from ETABS I.\r\n" +
                "Draft only. Different maxima can govern. Check torsion, effective depth, side bars and joints. Extra bars indicate demand zones only.";
        }
        props.PropertyValueChanged += (_, _) => Clear();
        Button("Calculate trials", Recalculate);
        Button("Selected BBS…", () =>
        {
            if (!Selected(out var selected)) throw new InvalidOperationException("Select a beam with a trial first.");
            using var form = new BarScheduleForm(selected.Beam.Mark, BarScheduleForm.BeamSeeds(selected.Beam, selected.Trial));
            form.ShowDialog(this);
        });
        Button("Export schedule…", () => ScheduleExport.Save(this, _schedule));
        Button(continuous ? "Line DXF…" : "Selected cage DXF…", ExportDxf);
        Button("Reviewed longitudinal detail…",()=>
        {
            if(!Selected(out var selected))throw new InvalidOperationException("Select a calculated trial.");
            var members=_line.Length>0?_line.Select(mark=>_drawings[mark]).ToArray():[selected];
            using var dialog=new BeamLongitudinalForm(members,modelReference??story,package);dialog.ShowDialog(this);
        });
        Button("Mixed / multilayer trial…",()=>
        {
            if(_grid.CurrentRow?.Cells[0].Value is not string mark)throw new InvalidOperationException("Select a source member row.");
            var member=items.Single(b=>b.Mark==mark);
            int? link=_drawings.TryGetValue(mark,out var trial)?trial.Trial.Link:null;
            using var dialog=new MultiLayerBeamForm(member,_input,modelReference??story,link);if(dialog.ShowDialog(this)==DialogResult.OK&&dialog.AcceptedBbs!=null){_mixed[mark]=dialog.AcceptedBbs;_notice.Text=$"{_mixed.Count} mixed BBS member(s) accepted; capture each selected group member before export."; }
        });
        var throughLine=new CheckBox{Text="Continuous mixed BBS (reviewed alignment)",AutoSize=true,Checked=false};
        tools.Controls.Add(throughLine);
        Button("Mixed selected-group BBS ZIP…",()=>
        {
            if(_grid.CurrentRow?.Cells[0].Value is not string mark)throw new InvalidOperationException("Select a member.");
            var marks=_line.Length>0?_line:[mark];
            if(marks.Any(m=>!_mixed.ContainsKey(m)))throw new InvalidOperationException("Review and accept mixed BBS separately for every selected group member first.");
            if(throughLine.Checked&&MessageBox.Show(this,"Confirm common elevation, aligned section centres and axes, matching grades and continuous straight bars. Group BBS replaces individual member cuts. No automatic laps or anchorage.","Continuous line review",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            using var d=new SaveFileDialog{Filter="Mixed grouped review ZIP|*.zip",FileName="mixed-selected-group-bbs.zip"};if(d.ShowDialog(this)!=DialogResult.OK)return;
            string temp=Path.Combine(Path.GetDirectoryName(d.FileName)!,Path.GetRandomFileName());try{if(!Path.GetExtension(d.FileName).Equals(".zip",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use ZIP extension.");using(var f=File.Create(temp))MixedBeamBbsReview.Package(f,marks.Select(m=>_mixed[m]).ToArray(),package,throughLine.Checked);File.Move(temp,d.FileName,true);}finally{File.Delete(temp);}
        });
        Button("Reviewed continuous / lap option…",()=>
        {
            if(package==null||_line.Length<2||_line.Any(m=>!_mixed.ContainsKey(m)))throw new InvalidOperationException("Select exact continuous beam line and accept reviewed mixed BBS for every member first.");
            using var dlg=new BeamContinuityForm(_line.Select(m=>_mixed[m]).ToArray(),package);dlg.ShowDialog(this);
        });
        tools.Controls.Add(_axon);
        Shown += (_, _) => Recalculate();
    }

    private readonly record struct Point3(double X, double Y, double Z);
    private sealed record Line(Point3 A, Point3 B, string Layer);

    // All drawing coordinates in mm. Longitudinal bars stop at zone boundaries for visual comparison only.
    private static IEnumerable<Line> Lines(BeamInput b, Trial t, bool skipStart)
    {
        Point3 P(BeamCageReview.P3 p)=>new(p.X,p.Y,p.Z);
        foreach(var bar in BeamCageReview.Bars(b,t))
            yield return new(P(bar.A),P(bar.B),bar.Group.EndsWith("_THROUGH")?"THROUGH":bar.Group.EndsWith("_EXTRA")?"EXTRA":"SIDE");
        for (int i = 0; i < t.Zones.Length; i++)
        {
            var zone = t.Zones[i];
            int spaces = t.Spaces(i);
            for (int j = i == 0 ? 0 : 1; j <= spaces; j++)
            {
                if (skipStart && (b.Reversed ? i == 2 && j == spaces : i == 0 && j == 0)) continue;
                double x = zone.Start + j * (zone.End - zone.Start) / spaces;
                foreach(var line in BeamCageReview.LinkAt(b,t,x))yield return new(P(line.A),P(line.B),line.Group);
            }
        }
    }

    private IEnumerable<Line> Scene(BeamInput selected)
    {
        double offset = 0;
        string[] marks = _line.Length > 0 ? _line : [selected.Mark];
        foreach (string mark in marks)
        {
            var (beam, trial) = _drawings[mark];
            Point3 Map(Point3 p) => new(offset + (beam.Reversed ? beam.Length - p.X : p.X), p.Y, p.Z);
            foreach (var l in Lines(beam, trial, offset > 0))
                yield return new(Map(l.A), Map(l.B), l.Layer);
            offset += beam.Length;
        }
    }

    private bool Selected(out (BeamInput Beam, Trial Trial) pair)
    {
        pair = default;
        return _grid.CurrentRow?.Cells[0].Value is string mark && _drawings.TryGetValue(mark, out pair);
    }

    private void PaintTrial(Graphics g)
    {
        if (_canvas.Width < 350 || _canvas.Height < 175) return;
        if (!Selected(out var drawing))
        {
            g.DrawString(_grid.CurrentRow?.Cells["Review"].Value?.ToString() ?? "Select a beam.", Font,
                Brushes.Firebrick, _canvas.ClientRectangle);
            return;
        }
        var (b, t) = drawing;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        double oblique = _axon.Checked ? .55 : 0;
        var members = (_line.Length > 0 ? _line.Select(mark => _drawings[mark].Beam) : new[]{b}).ToArray();
        var (span,height) = DrawingExtent.Measure(members.Select(m=>(m.Length,m.Width,m.Depth)),oblique);
        double sx = Math.Min((_canvas.Width - 68) / span, (_canvas.Height - 132) / height), sy = sx;
        // Equal drawing scale avoids misleading geometric proportions. This remains a schematic.
        PointF Map(Point3 p) => new((float)(34 + (p.X + p.Y * oblique) * sx), (float)(72 + (height - p.Z - p.Y * oblique) * sy));
        using var through = new Pen(Color.MidnightBlue, 2);
        using var extra = new Pen(Color.DarkOrange, 2);
        var lines = Scene(b).ToArray();
        foreach (var line in lines.OrderByDescending(l => l.Layer == "LINK"))
            g.DrawLine(line.Layer switch { "LINK" => Pens.LightSlateGray, "EXTRA" => extra, "SIDE" => Pens.SeaGreen, _ => through },
                Map(line.A), Map(line.B));
        double offset = 0;
        for (int k = 0; k < _line.Length; k++)
        {
            var part = _drawings[_line[k]].Beam;
            float x = (float)(34 + sx * offset), width = (float)(sx * part.Length);
            g.DrawLine(part == b ? extra : Pens.DimGray, x, 66, x + width, 66);
            if (width > 52) g.DrawString($"{k + 1} {(part.Reversed ? "←" : "→")}", Font, Brushes.Black, x + 2, 69);
            offset += part.Length;
        }
        g.DrawString($"{b.Mark}   {b.Width:0.#} × {b.Depth:0.#}   L {b.Length:0.#} mm   •   {(b.Reversed ? "J → I" : "I → J")}   •   Side {t.Side} / face   •   schematic",
            Font, Brushes.Black, 8, 4);
        for (int i = 0; i < t.Zones.Length; i++)
        {
            float x = 15 + (b.Reversed ? 2 - i : i) * (_canvas.Width - 20) / 3f;
            g.DrawString($"{t.Zones[i].Name}    Top {t.Top.Through} + {t.Top.Extra[i]}", Font, Brushes.MidnightBlue, x, 28);
            g.DrawString($"{t.Legs}L T{t.Link} @ {t.Pitch[i]}", Font, Brushes.SlateGray, x, 47);
            g.DrawString($"Bottom {t.Bottom.Through} + {t.Bottom.Extra[i]}", Font, Brushes.MidnightBlue, x, _canvas.Height - 51);
        }
        g.DrawString(t.Notice, Font, Brushes.Maroon, 8, _canvas.Height - 26);
    }

    private void ExportDxf()
    {
        if (!Selected(out var selected)) throw new InvalidOperationException("Select a beam with a trial first.");
        using var dialog = new SaveFileDialog { Filter = "3D line drawing|*.dxf", DefaultExt = "dxf", FileName = "Beam-trial" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        using var writer = new StreamWriter(dialog.FileName);
        void Pair(int code, object value) => writer.WriteLine(FormattableString.Invariant($"{code}\n{value}"));
        Pair(0, "SECTION"); Pair(2, "HEADER");
        Pair(9, "$ACADVER"); Pair(1, "AC1021"); Pair(9, "$INSUNITS"); Pair(70, 4); Pair(0, "ENDSEC");
        Pair(0, "SECTION"); Pair(2, "ENTITIES");
        Pair(0, "TEXT"); Pair(100, "AcDbEntity"); Pair(8, "0"); Pair(100, "AcDbText");
        Pair(10, 0); Pair(20, 0); Pair(30, selected.Beam.Depth + 80); Pair(40, 40);
        Pair(1, "NOT FOR CONSTRUCTION - TRIAL ONLY - steel demand zones, no anchorage or curtailment - mm"); Pair(100, "AcDbText");
        foreach (var l in Scene(selected.Beam))
        {
            Pair(0, "LINE"); Pair(100, "AcDbEntity"); Pair(8, l.Layer); Pair(100, "AcDbLine");
            Pair(10, l.A.X); Pair(20, l.A.Y); Pair(30, l.A.Z);
            Pair(11, l.B.X); Pair(21, l.B.Y); Pair(31, l.B.Z);
        }
        Pair(0, "ENDSEC"); Pair(0, "EOF");
    }
}
