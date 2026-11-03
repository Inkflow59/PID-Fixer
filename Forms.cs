using System.Text;
using PKHeX.Core;

namespace PIDFixer;

/// <summary>One analyzed Pokémon, ready to be shown in the preview.</summary>
public sealed class FixItem
{
    public required string Where { get; init; }
    public required PKM Original { get; init; }
    public required FixResult Result { get; init; }
    public required Action<PKM> Write { get; init; }

    public string Species => SpeciesName.GetSpeciesName(Original.Species, Loc.SpeciesLanguage);
    public bool CanApply => Result.Status == FixStatus.Fixed && Result.Result is not null;

    public string StatusText => Result.Status switch
    {
        FixStatus.Fixed => Loc.Get("st_fixed"),
        FixStatus.NothingToFix => Loc.Get("st_nothing"),
        FixStatus.Unsupported => Loc.Get("st_unsupported"),
        _ => Loc.Get("st_nosolution"),
    };

    public string PidText => CanApply
        ? $"{Original.PID:X8} / {Original.EncryptionConstant:X8} → {Result.Result!.PID:X8} / {Result.Result.EncryptionConstant:X8}"
        : $"{Original.PID:X8} / {Original.EncryptionConstant:X8}";

    public string IvText => CanApply ? $"{Ivs(Original)} → {Ivs(Result.Result!)}" : Ivs(Original);

    public string NoteText => CanApply
        ? (Result.Message.Length == 0 ? Result.Method : $"{Result.Method} — {Result.Message}")
        : Result.Status == FixStatus.NothingToFix ? "" : Result.Message;

    private static string Ivs(PKM pk) => $"{pk.IV_HP}/{pk.IV_ATK}/{pk.IV_DEF}/{pk.IV_SPA}/{pk.IV_SPD}/{pk.IV_SPE}";
}

/// <summary>Modal progress window running a background job.</summary>
public sealed class BusyForm : Form
{
    private readonly Label _label = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(12, 12, 12, 0) };
    private readonly ProgressBar _bar = new() { Dock = DockStyle.Top, Style = ProgressBarStyle.Marquee, Height = 22 };

    private BusyForm(string text)
    {
        Text = Loc.Get("busy_title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ControlBox = false;
        MaximizeBox = MinimizeBox = false;
        ClientSize = new Size(440, 80);
        _label.Text = text;
        Controls.Add(_bar);
        Controls.Add(_label);
    }

    public static T Run<T>(IWin32Window? owner, string text, Func<Action<int, int>, T> work)
    {
        using var form = new BusyForm(text);
        T result = default!;
        Exception? error = null;
        form.Shown += async (_, _) =>
        {
            try
            {
                result = await Task.Run(() => work((done, total) =>
                {
                    if (form.IsHandleCreated)
                        form.BeginInvoke(() =>
                        {
                            form._bar.Style = ProgressBarStyle.Blocks;
                            form._bar.Maximum = Math.Max(1, total);
                            form._bar.Value = Math.Min(done, form._bar.Maximum);
                            form._label.Text = Loc.Get("busy_save", done, total);
                        });
                }));
            }
            catch (Exception ex)
            {
                error = ex;
            }
            form.Close();
        };
        form.ShowDialog(owner);
        if (error is not null)
            throw new InvalidOperationException(error.Message, error);
        return result;
    }
}

/// <summary>Before/after review list with selectable rows, plus copy / CSV export.</summary>
public sealed class ReportForm : Form
{
    private readonly List<FixItem> _items;
    private readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true, GridLines = true };

    public IEnumerable<FixItem> Selected => _list.CheckedItems.Cast<ListViewItem>().Select(z => (FixItem)z.Tag!);

    public ReportForm(List<FixItem> items, string title)
    {
        _items = items;
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1100, 520);
        MinimumSize = new Size(760, 320);

        var hint = new Label { Dock = DockStyle.Top, Height = 28, Padding = new Padding(8, 8, 0, 0), Text = Loc.Get("preview_hint") };
        int fixedCount = items.Count(z => z.CanApply);
        int failed = items.Count(z => z.Result.Status is FixStatus.Unsupported or FixStatus.NoSolution);
        int ok = items.Count(z => z.Result.Status == FixStatus.NothingToFix);
        var summary = new Label { Dock = DockStyle.Bottom, Height = 24, Padding = new Padding(8, 4, 0, 0), Text = Loc.Get("summary", fixedCount, failed, ok) };

        _list.Columns.Add(Loc.Get("col_where"), 130);
        _list.Columns.Add(Loc.Get("col_species"), 100);
        _list.Columns.Add(Loc.Get("col_status"), 90);
        _list.Columns.Add(Loc.Get("col_pid"), 270);
        _list.Columns.Add(Loc.Get("col_ivs"), 250);
        _list.Columns.Add(Loc.Get("col_note"), 240);
        foreach (var item in items.Where(z => z.Result.Status != FixStatus.NothingToFix))
        {
            var row = new ListViewItem(item.Where) { Tag = item, Checked = item.CanApply };
            row.SubItems.Add(item.Species);
            row.SubItems.Add(item.StatusText);
            row.SubItems.Add(item.PidText);
            row.SubItems.Add(item.IvText);
            row.SubItems.Add(item.NoteText);
            if (!item.CanApply)
                row.ForeColor = SystemColors.GrayText;
            _list.Items.Add(row);
        }
        _list.ItemCheck += (_, e) =>
        {
            if (!((FixItem)_list.Items[e.Index].Tag!).CanApply)
                e.NewValue = CheckState.Unchecked;
        };

        var apply = new Button { Text = Loc.Get("btn_apply"), DialogResult = DialogResult.OK, Width = 110, Enabled = fixedCount > 0 };
        var cancel = new Button { Text = Loc.Get("btn_cancel"), DialogResult = DialogResult.Cancel, Width = 110 };
        var copy = new Button { Text = Loc.Get("btn_copy"), Width = 130 };
        var csv = new Button { Text = Loc.Get("btn_csv"), Width = 130 };
        copy.Click += (_, _) => Clipboard.SetText(BuildReport('\t'));
        csv.Click += (_, _) => SaveCsv();
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        buttons.Controls.AddRange([cancel, apply, csv, copy]);

        Controls.Add(_list);
        Controls.Add(summary);
        Controls.Add(buttons);
        Controls.Add(hint);
        AcceptButton = apply;
        CancelButton = cancel;
    }

    private string BuildReport(char sep)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(sep, Loc.Get("col_where"), Loc.Get("col_species"), Loc.Get("col_status"), Loc.Get("col_pid"), Loc.Get("col_ivs"), Loc.Get("col_note")));
        foreach (var i in _items.Where(z => z.Result.Status != FixStatus.NothingToFix))
            sb.AppendLine(string.Join(sep, new[] { i.Where, i.Species, i.StatusText, i.PidText, i.IvText, i.NoteText }.Select(z => sep == ',' ? $"\"{z.Replace("\"", "\"\"")}\"" : z)));
        return sb.ToString();
    }

    private void SaveCsv()
    {
        using var dialog = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "PID-Fixer-report.csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        File.WriteAllText(dialog.FileName, BuildReport(','), new UTF8Encoding(true));
        MessageBox.Show(this, Loc.Get("csv_saved"), Text);
    }
}
