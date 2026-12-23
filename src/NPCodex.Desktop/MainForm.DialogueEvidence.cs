using System.Drawing;
using System.Text;
using System.Windows.Forms;
using NPCodex.AI;

namespace NPCodex.Desktop;

public sealed partial class MainForm
{
    private readonly Button _viewEvidence = new()
    {
        Text = "View evidence…", AutoSize = true, Enabled = false
    };
    private DialogueEvidence? _dialogueEvidence;

    private void ShowDialogueEvidence()
    {
        if (_dialogueEvidence is not { } evidence) return;

        using var form = new Form
        {
            Text = "Dialogue evidence — DM only",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(1050, 780),
            MinimumSize = new Size(650, 450),
            Font = Font,
            ShowInTaskbar = false
        };
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        form.Controls.Add(root);
        root.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = (_generatedDraftContext is null
                ? "STALE DRAFTS — this is a previous generation, not current evidence. "
                : "Snapshot of the completed generation. ") +
                "DM only; not saved to campaign history. " +
                "Reply requests show the Ollama message formatting, not the model's internal token context.",
            ForeColor = _generatedDraftContext is null ? Color.DarkRed : SystemColors.ControlText
        }, 0, 0);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        root.Controls.Add(tabs, 0, 1);
        var selectionTab = new TabPage("Evidence selection");
        var requestsTab = new TabPage($"Reply requests ({evidence.Requests.Count})");
        tabs.TabPages.Add(selectionTab);
        tabs.TabPages.Add(requestsTab);

        static TextBox ReadOnlyText() => new()
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, WordWrap = true, BackColor = SystemColors.Window
        };

        var selection = ReadOnlyText();
        selection.Text = evidence.SelectionReport.ReplaceLineEndings(Environment.NewLine);
        selectionTab.Controls.Add(selection);
        var requestText = ReadOnlyText();
        var requestPicker = new ComboBox
        {
            Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList
        };
        var requestLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        requestLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        requestLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        requestsTab.Controls.Add(requestLayout);
        requestLayout.Controls.Add(requestPicker, 0, 0);
        requestLayout.Controls.Add(requestText, 0, 1);

        for (var i = 0; i < evidence.Requests.Count; i++)
        {
            var request = evidence.Requests[i];
            requestPicker.Items.Add($"{i + 1}. {request.Candidate} — {request.Outcome}");
        }
        requestPicker.SelectedIndexChanged += (_, _) =>
        {
            if (requestPicker.SelectedIndex < 0) return;
            var request = evidence.Requests[requestPicker.SelectedIndex];
            var text = new StringBuilder();
            text.AppendLine($"Model: {request.ModelName} | {request.Outcome}");
            text.AppendLine("Ollama requests a context window of 8192 tokens; effective model context may be shorter.");
            foreach (var message in request.Messages)
            {
                text.AppendLine();
                text.AppendLine($"--- {message.Role.ToUpperInvariant()} ---");
                text.AppendLine(message.Content);
            }
            requestText.Text = text.ToString().ReplaceLineEndings(Environment.NewLine);
            requestText.SelectionStart = 0;
        };
        if (requestPicker.Items.Count > 0) requestPicker.SelectedIndex = 0;
        else
        {
            requestPicker.Enabled = false;
            requestText.Text = "No reply-generation chat request: cautious drafts were prepared locally. " +
                "The memory query may still have used the embedding model.";
        }

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft
        };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.OK };
        var copy = new Button { Text = "Copy current view", AutoSize = true };
        copy.Click += (_, _) =>
        {
            var text = tabs.SelectedIndex == 0 ? selection.Text : requestText.Text;
            if (!string.IsNullOrWhiteSpace(text)) Clipboard.SetText(text);
        };
        buttons.Controls.Add(close);
        buttons.Controls.Add(copy);
        root.Controls.Add(buttons, 0, 2);
        form.AcceptButton = close;
        form.CancelButton = close;
        WindowPlacement.Attach(form, "DialogueEvidence", this);
        form.ShowDialog(this);
    }
}
