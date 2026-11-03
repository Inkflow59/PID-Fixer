using PKHeX.Core;

namespace PIDFixer;

/// <summary>
/// PKHeX plugin: fixes "PID+ correlation does not match what was expected for the Encounter's type" (generations 3 to 9).
/// </summary>
public sealed class PidFixerPlugin : IPlugin
{
    public string Name => "PID Fixer";
    public int Priority => 1;

    private ISaveFileProvider SaveFileEditor = null!;
    private IPKMView PKMEditor = null!;
    private ToolStripMenuItem? _menu;
    private ToolStripMenuItem _current = null!, _all = null!, _options = null!, _keepPid = null!, _language = null!, _en = null!, _fr = null!;

    ISaveFileProvider IPlugin.SaveFileEditor => SaveFileEditor;

    public void Initialize(params object[] args)
    {
        Settings.Load();
        SaveFileEditor = (ISaveFileProvider)Array.Find(args, z => z is ISaveFileProvider)!;
        PKMEditor = (IPKMView)Array.Find(args, z => z is IPKMView)!;
        var menu = (ToolStrip)Array.Find(args, z => z is ToolStrip)!;

        _menu = new ToolStripMenuItem(Name);
        _current = new ToolStripMenuItem();
        _current.Click += (_, _) => FixEditor();
        _all = new ToolStripMenuItem();
        _all.Click += (_, _) => FixSave();

        _options = new ToolStripMenuItem();
        _keepPid = new ToolStripMenuItem { CheckOnClick = true, Checked = Settings.KeepPid };
        _keepPid.CheckedChanged += (_, _) => { Settings.KeepPid = _keepPid.Checked; Settings.Save(); };
        _language = new ToolStripMenuItem();
        _en = new ToolStripMenuItem("English");
        _fr = new ToolStripMenuItem("Français");
        _en.Click += (_, _) => SetLanguage("en");
        _fr.Click += (_, _) => SetLanguage("fr");
        _language.DropDownItems.AddRange([_en, _fr]);
        _options.DropDownItems.AddRange([_keepPid, _language]);

        _menu.DropDownItems.AddRange([_current, _all, new ToolStripSeparator(), _options]);
        ApplyTexts();

        var tools = menu.Items.Find("Menu_Tools", false).FirstOrDefault() as ToolStripDropDownItem;
        if (tools is not null)
            tools.DropDownItems.Add(_menu);
        else
            menu.Items.Add(_menu);
    }

    public void NotifySaveLoaded() { }
    public bool TryLoadFile(string filePath) => false;

    private void SetLanguage(string language)
    {
        Loc.Language = language;
        Settings.Save();
        ApplyTexts();
    }

    private void ApplyTexts()
    {
        _current.Text = Loc.Get("menu_current");
        _all.Text = Loc.Get("menu_save");
        _options.Text = Loc.Get("menu_options");
        _keepPid.Text = Loc.Get("opt_keep_pid");
        _language.Text = Loc.Get("menu_language");
        _en.Checked = Loc.Language == "en";
        _fr.Checked = Loc.Language == "fr";
    }

    private void FixEditor()
    {
        var pk = PKMEditor.PreparePKM();
        if (pk.Format < 3)
        {
            MessageBox.Show(Loc.Get("gen12"), Name);
            return;
        }

        var result = BusyForm.Run(null, Loc.Get("busy_text"), _ => PidFixer.TryFix(pk));
        if (result.Status == FixStatus.NothingToFix)
        {
            MessageBox.Show(Loc.Get("nothing_to_do"), Name);
            return;
        }
        var item = new FixItem { Where = Loc.Get("editor"), Original = pk, Result = result, Write = fixedPk => PKMEditor.PopulateFields(fixedPk, false) };
        Review([item], reload: false);
    }

    private void FixSave()
    {
        var sav = SaveFileEditor.SAV;
        if (sav.Generation < 3)
        {
            MessageBox.Show(Loc.Get("save_gen12"), Name);
            return;
        }

        var jobs = new List<(string Where, PKM Pk, Action<PKM> Write)>();
        var party = sav.PartyData;
        for (int i = 0; i < party.Count; i++)
        {
            int index = i;
            jobs.Add((Loc.Get("party", i + 1), party[i], p => sav.SetPartySlotAtIndex(p, index)));
        }
        var box = sav.BoxData;
        for (int i = 0; i < box.Count; i++)
        {
            int b = i / sav.BoxSlotCount, s = i % sav.BoxSlotCount;
            jobs.Add((Loc.Get("box", b + 1, s + 1), box[i], p => sav.SetBoxSlotAtIndex(p, b, s)));
        }
        jobs.RemoveAll(z => z.Pk.Species == 0 || z.Pk.Format < 3);

        var items = BusyForm.Run(null, Loc.Get("busy_text"), report =>
        {
            var list = new List<FixItem>();
            for (int i = 0; i < jobs.Count; i++)
            {
                report(i + 1, jobs.Count);
                var (where, pk, write) = jobs[i];
                list.Add(new FixItem { Where = where, Original = pk, Result = PidFixer.TryFix(pk), Write = write });
            }
            return list;
        });

        if (items.All(z => z.Result.Status == FixStatus.NothingToFix))
        {
            MessageBox.Show(Loc.Get("nothing_to_do"), Name);
            return;
        }
        Review(items, reload: true);
    }

    private void Review(List<FixItem> items, bool reload)
    {
        using var form = new ReportForm(items, $"{Name} — {Loc.Get("preview_title")}");
        if (form.ShowDialog() != DialogResult.OK)
            return;

        int count = 0;
        foreach (var item in form.Selected)
        {
            item.Write(item.Result.Result!);
            count++;
        }
        if (reload && count > 0)
            SaveFileEditor.ReloadSlots();
        MessageBox.Show(Loc.Get("applied", count), Name);
    }
}
