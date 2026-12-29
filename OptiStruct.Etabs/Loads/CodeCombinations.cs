namespace CSiNET8PluginExample1;

/// <summary>Load combinations of ASCE/SEI 7-22 and EN 1990. The Indian set stays in <see cref="LoadStudies.Generate"/>.</summary>
internal static class CodeCombinations
{
    internal const string Indian = "Indian (IS 456, IS 1893)", Asce = "American (ASCE 7-22)", Euro = "Eurocode (EN 1990)";
    internal const string FullLive = "Live, not reduced", RoofLive = "Roof live", Snow = "Snow", Rain = "Rain", Earth = "Earth pressure";
    internal static readonly string[] Codes = [Indian, Asce, Euro];
    internal static readonly string[] MoreRoles = [FullLive, RoofLive, Snow, Rain, Earth];
    internal static readonly string[] LiveCategories = ["A, B or G", "C, D or F"];

    /// <param name="ReducedLive">ASCE 7-22 2.3.1 and 2.3.6, exception 1: 0.5 on the live load where it is 4.78 kN/m² or less.</param>
    /// <param name="PermanentEarth">ASCE 7-22: earth pressure that resists keeps 0.9 (0.6 in service) only where it is permanent.</param>
    /// <param name="Split610">EN 1990 (6.10a) and (6.10b) in place of (6.10).</param>
    internal sealed record Options(bool Strength, bool Service, bool Orthogonal, double Sds = 0, double Rho = 1, bool ReducedLive = false,
        bool PermanentEarth = false, string Category = "A, B or G", bool HighSnow = false, bool Split610 = false);

    internal static List<LoadStudies.Combination> Generate(string code, Dictionary<string, string> roles, Options o, string prefix, int uls, int sls)
    {
        LoadStudies.RequireRoles(roles, prefix, [.. LoadStudies.Roles, .. MoreRoles]);
        if (code is not (Asce or Euro)) throw new ArgumentException("Choose the American or the Eurocode combinations.");
        if (!o.Strength && !o.Service || Math.Min(uls, sls) < 1) throw new ArgumentException("Choose the families and their first numbers.");
        string[] For(string role) => [.. roles.Where(p => p.Value == role).Select(p => p.Key)];
        void Refuse(string role, string why) { if (For(role).Length > 0) throw new ArgumentException($"{string.Join(", ", For(role))}: {why}"); }
        if (For("Dead").Length == 0) throw new ArgumentException("Assign a dead load case first.");
        Refuse("Other gravity", "this set needs to know the kind of load. Choose Dead, Live, Roof live, Snow or Earth pressure.");

        var rows = new List<LoadStudies.Combination>();
        var seen = new HashSet<string>();
        void Emit(string family, string basis, (string Role, double Factor)[] gravity, params (string Case, double Factor, int Axis)[] lateral)
        {
            var terms = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var (role, factor) in gravity) if (factor != 0) foreach (string name in For(role)) terms.Add(name, Math.Round(factor, 6));
            foreach (var t in lateral) terms.Add(t.Case, Math.Round(t.Factor, 6));
            if (!seen.Add(family + string.Join("|", terms.OrderBy(p => p.Key).Select(p => $"{p.Key.Length}:{p.Key}={p.Value:R}")))) return;
            if (rows.Count >= 5000) throw new InvalidOperationException("Over 5,000 combinations. Narrow the case selection.");
            rows.Add(new(prefix + (family == "ULS" ? uls++ : sls++), family, terms) { Basis = basis });
        }
        var winds = For("Wind").SelectMany(w => new[] { (Case: w, Factor: 1.0, Axis: -1), (Case: w, Factor: -1.0, Axis: -1) }).ToArray();
        var quakes = LoadStudies.Directional(roles, o.Orthogonal).ToArray();
        (string, double, int) By((string Case, double Factor, int Axis) t, double k) => (t.Case, t.Factor * k, t.Axis);
        bool earth = For(Earth).Length > 0;

        if (code == Asce)
        {
            if (quakes.Length > 0 && (!double.IsFinite(o.Sds) || o.Sds is <= 0 or > 4)) throw new ArgumentException("Enter SDS for the vertical earthquake effect 0.2 SDS D (ASCE 7-22 12.4.2.2).");
            if (o.Rho is not (1 or 1.3)) throw new ArgumentException("The redundancy factor is 1.0 or 1.3 (ASCE 7-22 12.3.4).");
            foreach (string z in new[] { "Static Z", "Spectrum Z" }) Refuse(z, "the vertical effect is taken as 0.2 SDS D here (ASCE 7-22 12.4.2.2). Set this case to Ignore.");
            // One roof load at a time: with the live load as the main load, and as the main load itself.
            (string Role, double Companion, double Lead, double Asd)[] roofs =
                [.. new[] { (RoofLive, .5, 1.6, 1.0), (Snow, .3, 1.0, .7), (Rain, .5, 1.6, 1.0) }.Where(r => For(r.Item1).Length > 0)];
            (string Role, double Companion, double Lead, double Asd)[] with = roofs.Length > 0 ? roofs : [("", 0, 0, 0)];
            double half = o.ReducedLive ? .5 : 1, ev = quakes.Length > 0 ? .2 * o.Sds : 0;
            (string, double)[] Live(double k, double full) => [("Live", k), (FullLive, full)];
            if (o.Strength) foreach (double h in earth ? new[] { 1.6, o.PermanentEarth ? .9 : 0 } : [0])
            {
                void Add(string number, double dead, (string, double)[] gravity, params (string, double, int)[] lateral) =>
                    Emit("ULS", $"ASCE 7-22 {(number is "6" or "7" ? "2.3.6" : "2.3.1")}, combination {number}", [("Dead", dead), (Earth, h), .. gravity], lateral);
                Add("1a", 1.4, []);
                foreach (var r in with) Add("2a", 1.2, [.. Live(1.6, 1.6), (r.Role, r.Companion)]);
                foreach (var r in roofs)
                {
                    Add("3a", 1.2, [.. Live(half, 1), (r.Role, r.Lead)]);
                    foreach (var w in winds) Add("3a", 1.2, [(r.Role, r.Lead)], By(w, .5));
                }
                foreach (var w in winds)
                {
                    foreach (var r in with) Add("4a", 1.2, [.. Live(half, 1), (r.Role, r.Companion)], w);
                    Add("4a", 1.2, [], w); // 2.3.1: the effects of loads not acting
                    Add("5a", .9, [], w);
                }
                foreach (var q in quakes)
                {
                    var e = q.Select(t => By(t, o.Rho)).ToArray();
                    Add("6", 1.2 + ev, [.. Live(half, 1), (Snow, .15)], e);
                    Add("6", 1.2 + ev, [], e);
                    Add("7", .9 - ev, [], e);
                }
            }
            if (o.Service) foreach (double h in earth ? new[] { 1, o.PermanentEarth ? .6 : 0 } : [0])
            {
                void Add(string number, double dead, (string, double)[] gravity, params (string, double, int)[] lateral) =>
                    Emit("SLS", $"ASCE 7-22 {(number is "8" or "9" or "10" ? "2.4.5" : "2.4.1")}, combination {number}", [("Dead", dead), (Earth, h), .. gravity], lateral);
                Add("1a", 1, []);
                Add("2a", 1, Live(1, 1));
                foreach (var r in roofs) { Add("3a", 1, [(r.Role, r.Asd)]); Add("4a", 1, [.. Live(.75, .75), (r.Role, .75 * r.Asd)]); }
                foreach (var w in winds)
                {
                    Add("5a", 1, [], By(w, .6));
                    foreach (var r in with) Add("6a", 1, [.. Live(.75, .75), (r.Role, .75 * r.Asd)], By(w, .45));
                    Add("7a", .6, [], By(w, .6));
                }
                foreach (var q in quakes)
                {
                    Add("8", 1 + .7 * ev, [], [.. q.Select(t => By(t, .7 * o.Rho))]);
                    Add("9", 1 + .525 * ev, [.. Live(.75, .75), (Snow, .1)], [.. q.Select(t => By(t, .525 * o.Rho))]);
                    Add("10", .6 - .7 * ev, [], [.. q.Select(t => By(t, .7 * o.Rho))]);
                }
            }
        }
        else
        {
            Refuse(Rain, "EN 1990 Table A1.1 has no rain load. Choose Ignore or another kind.");
            if (!LiveCategories.Contains(o.Category)) throw new ArgumentException("Choose the category of the live load.");
            // ψ0, ψ1, ψ2 of EN 1990 Table A1.1, recommended values.
            var (live1, live2) = o.Category == LiveCategories[0] ? (.5, .3) : (.7, .6);
            var (snow0, snow1, snow2) = o.HighSnow ? (.7, .5, .2) : (.5, .2, 0.0);
            var actions = new (string Role, double Psi0, double Psi1, double Psi2)[] { ("Live", .7, live1, live2), (FullLive, 1, .9, .8), (RoofLive, 0, 0, 0), (Snow, snow0, snow1, snow2) }
                .Where(a => For(a.Role).Length > 0).ToArray();
            const double wind0 = .6, wind1 = .2;
            // Each variable action leads once; the others follow with their own factor.
            void Lead(string family, string basis, double dead, double lead, double others, Func<(string Role, double Psi0, double Psi1, double Psi2), double> first,
                Func<(string Role, double Psi0, double Psi1, double Psi2), double> next, double windFirst, double windNext, (string, double, int)? w)
            {
                foreach (var a in actions)
                    Emit(family, $"{basis}, {a.Role.ToLowerInvariant()} leading", [("Dead", dead), (Earth, dead), .. actions.Select(b => (b.Role, b.Role == a.Role ? lead * first(b) : others * next(b)))],
                        w is { } x && windNext != 0 ? [By(x, others * windNext)] : []);
                if (w is { } y) Emit(family, $"{basis}, wind leading", [("Dead", dead), (Earth, dead), .. actions.Select(b => (b.Role, others * next(b)))], By(y, lead * windFirst));
            }
            (string, double, int)?[] options = [null, .. winds.Select(w => ((string, double, int)?)w)];
            if (o.Strength)
            {
                string all = o.Split610 ? "EN 1990 (6.10b)" : "EN 1990 (6.10)"; double heavy = o.Split610 ? .85 * 1.35 : 1.35;
                Emit("ULS", o.Split610 ? "EN 1990 (6.10a)" : all, [("Dead", 1.35), (Earth, 1.35)]);
                foreach (var w in options)
                {
                    if (o.Split610) Emit("ULS", "EN 1990 (6.10a)", [("Dead", 1.35), (Earth, 1.35), .. actions.Select(a => (a.Role, 1.5 * a.Psi0))], w is { } x ? [By(x, 1.5 * wind0)] : []);
                    Lead("ULS", all, heavy, 1.5, 1.5, _ => 1, a => a.Psi0, 1, wind0, w);
                }
                foreach (var w in winds)
                {
                    Emit("ULS", all + ", wind alone", [("Dead", heavy), (Earth, heavy)], By(w, 1.5));
                    Emit("ULS", all + ", dead load helps", [("Dead", 1), (Earth, 1)], By(w, 1.5));
                    if (earth) { Emit("ULS", all + ", earth pressure helps", [("Dead", heavy), (Earth, 1)], By(w, 1.5)); Emit("ULS", all + ", dead load helps", [("Dead", 1), (Earth, heavy)], By(w, 1.5)); }
                }
                if (earth) { Emit("ULS", all + ", dead load helps", [("Dead", 1), (Earth, 1.35)]); Emit("ULS", all + ", earth pressure helps", [("Dead", 1.35), (Earth, 1)]); }
                foreach (var q in quakes)
                {
                    Emit("ULS", "EN 1990 6.4.3.4, EN 1998-1 4.3.3.5", [("Dead", 1), (Earth, 1), .. actions.Select(a => (a.Role, a.Psi2))], q);
                    Emit("ULS", "EN 1990 6.4.3.4, EN 1998-1 4.3.3.5, no live load", [("Dead", 1), (Earth, 1)], q);
                }
            }
            if (o.Service)
            {
                Emit("SLS", "EN 1990 Table A1.4, permanent loads", [("Dead", 1), (Earth, 1)]);
                foreach (var w in options)
                {
                    Lead("SLS", "EN 1990 Table A1.4, characteristic", 1, 1, 1, _ => 1, a => a.Psi0, 1, wind0, w);
                    Lead("SLS", "EN 1990 Table A1.4, frequent", 1, 1, 1, a => a.Psi1, a => a.Psi2, wind1, 0, w);
                }
                foreach (var w in winds) Emit("SLS", "EN 1990 Table A1.4, characteristic, wind alone", [("Dead", 1), (Earth, 1)], w);
                Emit("SLS", "EN 1990 Table A1.4, quasi-permanent", [("Dead", 1), (Earth, 1), .. actions.Select(a => (a.Role, a.Psi2))]);
            }
        }
        if (rows.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Count)
            throw new ArgumentException("Number ranges overlap. Increase the starting values.");
        return rows;
    }
}
