using System.Text;
using SlideGenius.Core.Animation;
using SlideGenius.Core.Model;
using static SlideGenius.Pptx.Dml;

namespace SlideGenius.Pptx;

/// <summary>Animasyon ve geçişleri gerçek PowerPoint zamanlama ağacına yazar.</summary>
static class TimingWriter
{
    public static string Transition(Transition t, out bool any)
    {
        any = t.Kind != TransitionKind.None || !t.OnClick || t.AutoAfterMs != null; if (!any) return "";
        string d = t.Direction switch { Dir.Left => "l", Dir.Right => "r", Dir.Up => "u", _ => "d" };
        string Body(bool fb) => t.Kind switch { TransitionKind.Fade => "<p:fade/>", TransitionKind.Push => $"<p:push dir=\"{d}\"/>", TransitionKind.Wipe => $"<p:wipe dir=\"{d}\"/>", TransitionKind.Split => $"<p:split orient=\"{(t.Direction is Dir.Up or Dir.Down ? "horz" : "vert")}\" dir=\"out\"/>", TransitionKind.Zoom => "<p:zoom dir=\"in\"/>", TransitionKind.Morph => fb ? "<p:fade/>" : "<p159:morph option=\"byObject\"/>", _ => "" };
        string attr = $" spd=\"{(t.DurationMs <= 500 ? "fast" : t.DurationMs <= 1000 ? "med" : "slow")}\"", adv = (t.OnClick ? "" : " advClick=\"0\"") + (t.AutoAfterMs is { } a ? $" advTm=\"{a}\"" : "");
        if (t.Kind == TransitionKind.None) return $"<p:transition{adv}/>";
        bool m = t.Kind == TransitionKind.Morph; string req = m ? "p159" : "p14", ns = m ? "xmlns:p159=\"http://schemas.microsoft.com/office/powerpoint/2015/09/main\" xmlns:p14=\"" + NsP14 + "\"" : "xmlns:p14=\"" + NsP14 + "\"";
        return $"<mc:AlternateContent xmlns:mc=\"{NsMc}\"><mc:Choice {ns} Requires=\"{req}\"><p:transition{attr} p14:dur=\"{t.DurationMs}\"{adv}>{Body(false)}</p:transition></mc:Choice><mc:Fallback><p:transition{attr}{adv}>{Body(true)}</p:transition></mc:Fallback></mc:AlternateContent>";
    }

    /// <param name="media">Slayttaki ses/video: nesne ve şekil numarası.</param>
    public static string Timing(Slide s, double sw, double sh, IReadOnlyDictionary<string, int> ids, List<(MediaElement M, int Spid)> media, out int written)
    {
        written = 0; var tl = new AnimationTimeline(s, sw, sh); int id = 3; var main = new StringBuilder(); var bld = new List<string>(); var autoMedia = media.Where(m => m.M.Start == MediaStart.Auto).ToList(); var clickMedia = media.Where(m => m.M.Start == MediaStart.OnClick).ToList();
        if (tl.Steps.Count == 0 && media.Count == 0) return "";
        var steps = tl.Steps.Select(x => (x.OnClick, Items: x.Items.Where(i => !i.Anim.EditorOnly && ids.ContainsKey(i.Anim.TargetId)).ToList())).Where(x => x.Items.Count > 0).ToList(); bool mediaDone = autoMedia.Count == 0;
        if (!mediaDone && (steps.Count == 0 || steps[0].OnClick)) steps.Insert(0, (false, []));
        foreach (var (click, items) in steps)
        {
            main.Append($"<p:par><p:cTn id=\"{id++}\" fill=\"hold\"><p:stCondLst><p:cond delay=\"indefinite\"/>{(click ? "" : "<p:cond evt=\"onBegin\" delay=\"0\"><p:tn val=\"2\"/></p:cond>")}</p:stCondLst><p:childTnLst>"); bool first = true;
            var groups = items.GroupBy(i => i.GroupMs).OrderBy(g => g.Key).Select(g => (g.Key, List: g.ToList())).ToList(); if (groups.Count == 0) groups.Add((0, []));
            foreach (var (gs, list) in groups)
            {
                main.Append($"<p:par><p:cTn id=\"{id++}\" fill=\"hold\"><p:stCondLst><p:cond delay=\"{gs}\"/></p:stCondLst><p:childTnLst>"); bool gf = true;
                if (!mediaDone && !click) { foreach (var (_, sp) in autoMedia) { main.Append($"<p:par><p:cTn id=\"{id++}\" presetID=\"1\" presetClass=\"mediacall\" presetSubtype=\"0\" fill=\"hold\" nodeType=\"{(gf ? "afterEffect" : "withEffect")}\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst><p:cmd type=\"call\" cmd=\"playFrom(0.0)\"><p:cBhvr><p:cTn id=\"{id++}\" dur=\"1\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"{sp}\"/></p:tgtEl></p:cBhvr></p:cmd></p:childTnLst></p:cTn></p:par>"); gf = false; } mediaDone = true; }
                foreach (var it in list) { main.Append(Effect(it.Anim, ids[it.Anim.TargetId], ref id, click && first ? "clickEffect" : gf ? "afterEffect" : "withEffect", sw, sh)); written++; first = gf = false; bld.Add(it.Anim.TargetId); }
                main.Append("</p:childTnLst></p:cTn></p:par>");
            }
            main.Append("</p:childTnLst></p:cTn></p:par>");
        }
        var sb = new StringBuilder("<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst>");
        if (main.Length > 0) sb.Append("<p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"2\" dur=\"indefinite\" nodeType=\"mainSeq\"><p:childTnLst>").Append(main).Append("</p:childTnLst></p:cTn><p:prevCondLst><p:cond evt=\"onPrev\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:prevCondLst><p:nextCondLst><p:cond evt=\"onNext\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst></p:seq>");
        foreach (var (m, sp) in media) sb.Append($"<p:{(m.IsVideo ? "video" : "audio")}><p:cMediaNode vol=\"{(m.Muted ? 0 : m.Volume * 1000)}\"{(m.Muted ? " mute=\"1\"" : "")}{(m.IsVideo ? "" : " showWhenStopped=\"0\"")}><p:cTn id=\"{id++}\" fill=\"hold\" display=\"0\"{(m.Loop ? " repeatCount=\"indefinite\"" : "")}><p:stCondLst><p:cond delay=\"indefinite\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"{sp}\"/></p:tgtEl></p:cMediaNode></p:{(m.IsVideo ? "video" : "audio")}>");
        foreach (var (m, sp) in clickMedia)
            sb.Append($"<p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"{id++}\" restart=\"whenNotActive\" fill=\"hold\" evtFilter=\"cancelBubble\" nodeType=\"interactiveSeq\"><p:stCondLst><p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"{sp}\"/></p:tgtEl></p:cond></p:stCondLst><p:endSync evt=\"end\" delay=\"0\"><p:rtn val=\"all\"/></p:endSync><p:childTnLst><p:par><p:cTn id=\"{id++}\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst><p:par><p:cTn id=\"{id++}\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst><p:par><p:cTn id=\"{id++}\" presetID=\"2\" presetClass=\"mediacall\" presetSubtype=\"0\" fill=\"hold\" nodeType=\"clickEffect\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst><p:cmd type=\"call\" cmd=\"togglePause\"><p:cBhvr><p:cTn id=\"{id++}\" dur=\"1\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"{sp}\"/></p:tgtEl></p:cBhvr></p:cmd></p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn><p:nextCondLst><p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"{sp}\"/></p:tgtEl></p:cond></p:nextCondLst></p:seq>");
        sb.Append("</p:childTnLst></p:cTn></p:par></p:tnLst>");
        var b = bld.Distinct().Select(t => (E: s.Elements.FirstOrDefault(e => e.Id == t), Id: ids[t])).Where(x => x.E is ShapeElement { Text.IsEmpty: false } or IconElement or FreeformElement or ShapeElement).ToList();
        if (b.Count > 0) { sb.Append("<p:bldLst>"); foreach (var (e, sp) in b) sb.Append($"<p:bldP spid=\"{sp}\" grpId=\"0\"{(e is ShapeElement { IsTextBox: true } ? "" : " animBg=\"1\"")}/>"); sb.Append("</p:bldLst>"); }
        return sb.Append("</p:timing>").ToString();
    }

    static string Effect(ElementAnimation a, int sp, ref int id, string node, double sw, double sh)
    {
        int nid = id; string T() => $"<p:tgtEl><p:spTgt spid=\"{sp}\"/></p:tgtEl>"; bool exit = a.Category == AnimCategory.Exit; int dur = Math.Max(1, a.DurationMs);
        string C(int d, string extra = "", string st = "") => $"<p:cTn id=\"{nid++}\" dur=\"{d}\"{extra}>{(st == "" ? "" : $"<p:stCondLst><p:cond delay=\"{st}\"/></p:stCondLst>")}</p:cTn>";
        string Vis(bool v, int at) => $"<p:set><p:cBhvr>{C(1, " fill=\"hold\"", at.ToString())}{T()}<p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"{(v ? "visible" : "hidden")}\"/></p:to></p:set>";
        string Anim(string attr, string from, string to, string mode = "") => $"<p:anim calcmode=\"lin\" valueType=\"num\"{mode}><p:cBhvr{(mode == "" ? "" : " additive=\"base\"")}>{C(dur, " fill=\"hold\"")}{T()}<p:attrNameLst><p:attrName>{attr}</p:attrName></p:attrNameLst></p:cBhvr><p:tavLst><p:tav tm=\"0\"><p:val><p:{(double.TryParse(from, out _) ? "flt" : "str")}Val val=\"{from}\"/></p:val></p:tav><p:tav tm=\"100000\"><p:val><p:{(double.TryParse(to, out _) ? "flt" : "str")}Val val=\"{to}\"/></p:val></p:tav></p:tavLst></p:anim>";
        string Filt(string f) => $"<p:animEffect transition=\"{(exit ? "out" : "in")}\" filter=\"{f}\"><p:cBhvr>{C(dur)}{T()}</p:cBhvr></p:animEffect>";
        int outer = nid++; int preset, sub = 0; string cls, body, extra = "";
        if (a.Category is AnimCategory.Entrance or AnimCategory.Exit)
        {
            cls = exit ? "exit" : "entr"; int dsub = a.Direction switch { Dir.Left => 8, Dir.Right => 2, Dir.Up => 1, _ => 4 }; string pre = exit ? "" : Vis(true, 0), post = exit ? Vis(false, Math.Max(0, dur - 1)) : "";
            switch (a.Effect)
            {
                case AnimEffect.Appear: preset = 1; body = exit ? Vis(false, 0) : Vis(true, 0); pre = post = ""; break;
                case AnimEffect.Fade: preset = 10; body = Filt("fade"); break;
                case AnimEffect.Wipe: preset = 22; sub = dsub; body = Filt($"wipe({a.Direction switch { Dir.Left => "left", Dir.Right => "right", Dir.Up => "up", _ => "down" }})"); break;
                case AnimEffect.Zoom: preset = 23; sub = exit ? 32 : 16; body = exit ? Anim("ppt_w", "ppt_w", "0") + Anim("ppt_h", "ppt_h", "0") : Anim("ppt_w", "0", "#ppt_w") + Anim("ppt_h", "0", "#ppt_h"); break;
                case AnimEffect.Float: preset = a.Direction == Dir.Up ? 47 : 42; { string y = a.Direction == Dir.Up ? "-.1" : "+.1"; body = Filt("fade") + (exit ? Anim("ppt_x", "ppt_x", "ppt_x") + Anim("ppt_y", "ppt_y", "ppt_y" + y) : Anim("ppt_x", "#ppt_x", "#ppt_x") + Anim("ppt_y", "#ppt_y" + y, "#ppt_y")); } break;
                default:
                    preset = 2; sub = dsub; var (ox, oy) = a.Direction switch { Dir.Left => ("0-#ppt_w/2", "#ppt_y"), Dir.Right => ("1+#ppt_w/2", "#ppt_y"), Dir.Up => ("#ppt_x", "0-#ppt_h/2"), _ => ("#ppt_x", "1+#ppt_h/2") };
                    body = exit ? AnimB("ppt_x", "ppt_x", ox.Replace("#", "")) + AnimB("ppt_y", "ppt_y", oy.Replace("#", "")) : AnimB("ppt_x", ox, "#ppt_x") + AnimB("ppt_y", oy, "#ppt_y"); break;
            }
            body = pre + body + post;
        }
        else if (a.Category == AnimCategory.Motion)
        { cls = "path"; preset = 0; extra = " accel=\"50000\" decel=\"50000\""; body = $"<p:animMotion origin=\"layout\" path=\"M 0 0 L {D(a.Dx / sw)} {D(a.Dy / sh)}\" pathEditMode=\"relative\" ptsTypes=\"AA\"><p:cBhvr>{C(dur, " fill=\"hold\"")}{T()}<p:attrNameLst><p:attrName>ppt_x</p:attrName><p:attrName>ppt_y</p:attrName></p:attrNameLst></p:cBhvr></p:animMotion>"; }
        else
        {
            cls = "emph"; string Sc(double by, int d, string st, bool rev) => $"<p:animScale><p:cBhvr>{C(d, (rev ? " autoRev=\"1\"" : "") + " fill=\"hold\"", st)}{T()}</p:cBhvr><p:by x=\"{(int)(by * 1000)}\" y=\"{(int)(by * 1000)}\"/></p:animScale>";
            switch (a.Effect)
            {
                case AnimEffect.Spin: preset = 8; body = $"<p:animRot by=\"{(long)((a.Amount == 120 ? 360 : a.Amount) * 60000)}\"><p:cBhvr>{C(dur, " fill=\"hold\"")}{T()}<p:attrNameLst><p:attrName>r</p:attrName></p:attrNameLst></p:cBhvr></p:animRot>"; break;
                case AnimEffect.GrowShrink: preset = 6; body = Sc(a.Amount, dur, "", false); break;
                default: preset = 26; body = $"<p:animEffect transition=\"out\" filter=\"fade\"><p:cBhvr>{C(dur, " tmFilter=\"0, 0; .2, .5; .8, .5; 1, 0\"")}{T()}</p:cBhvr></p:animEffect>" + (a.Effect == AnimEffect.Fade ? "" : Sc(108, Math.Max(1, dur / 2), "", true)); break;
            }
        }
        string rep = a.Repeat == 0 ? " repeatCount=\"indefinite\"" : a.Repeat > 1 ? $" repeatCount=\"{a.Repeat * 1000}\"" : ""; id = nid;
        return $"<p:par><p:cTn id=\"{outer}\" presetID=\"{preset}\" presetClass=\"{cls}\" presetSubtype=\"{sub}\"{rep}{extra} fill=\"hold\" grpId=\"0\" nodeType=\"{node}\"><p:stCondLst><p:cond delay=\"{a.DelayMs}\"/></p:stCondLst><p:childTnLst>{body}</p:childTnLst></p:cTn></p:par>";
        string AnimB(string at, string f, string t) => Anim(at, f, t, " ").Replace("valueType=\"num\" >", "valueType=\"num\">");
    }
}
