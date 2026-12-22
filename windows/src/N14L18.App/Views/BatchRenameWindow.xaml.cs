using System.Windows;
using N14L18.Core.Interfaces;
using N14L18.Core.Models;

namespace N14L18.App.Views;

public partial class BatchRenameWindow : Window
{
    private readonly IReadOnlyList<FileItem> _items;
    private readonly IBatchRenameService _service;
    private readonly IUndoService _undoService;
    private readonly Action _onApplied;
    private IReadOnlyList<BatchRenamePreviewItem> _preview = Array.Empty<BatchRenamePreviewItem>();

    public BatchRenameWindow(IReadOnlyList<FileItem> items, IBatchRenameService service, IUndoService undoService, Action onApplied)
    {
        InitializeComponent();
        App.ApplyTitleBarTheme(this);
        _items = items;
        _service = service;
        _undoService = undoService;
        _onApplied = onApplied;
        RebuildPreview();
    }

    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        RebuildPreview();
    }

    private void RebuildPreview()
    {
        int start = int.TryParse(StartNumBox.Text, out int s) ? s : 1;
        int step = int.TryParse(StepNumBox.Text, out int st) && st >= 1 ? st : 1;
        int pad = int.TryParse(PadNumBox.Text, out int p) ? p : 2;

        var opts = new BatchRenameOptions
        {
            Prefix = PrefixBox.Text,
            Suffix = SuffixBox.Text,
            FindText = FindBox.Text,
            ReplaceText = ReplaceBox.Text,
            CaseSensitiveReplace = CaseSensitiveCheck.IsChecked == true,
            ApplyToExtension = ApplyExtCheck.IsChecked == true,
            UseNumbering = NumberingCheck.IsChecked == true,
            NumberingPattern = PatternBox.Text,
            StartNumber = start,
            NumberStep = step,
            NumberPadding = pad
        };

        _preview = _service.BuildPreview(_items, opts);
        PreviewList.ItemsSource = _preview;

        int errors = _preview.Count(x => x.HasError);
        int changes = _preview.Count(x => x.HasChange);
        ApplyBtn.IsEnabled = errors == 0 && changes > 0;
        StatusText.Text = errors > 0
            ? $"{errors} conflict(s) or invalid name(s) detected — fix before applying."
            : $"{changes} of {_preview.Count} item(s) will be renamed.";
    }

    private async void OnApplyClick(object sender, RoutedEventArgs e)
    {
        ApplyBtn.IsEnabled = false;
        var res = await _service.ApplyAsync(_preview);
        if (res.MovedPairs.Count > 0)
        {
            _undoService.Record(new UndoRecord
            {
                Kind = UndoActionKind.BatchRename,
                Description = $"Batch rename {res.MovedPairs.Count} item(s)",
                PathPairs = res.MovedPairs.ToList()
            });
        }
        _onApplied();

        if (res.Errors.Count > 0)
        {
            string details = string.Join(Environment.NewLine, res.Errors.Select(err => $"{err.Path}: {err.Message}"));
            new ErrorDialog("Batch Rename Errors", res.SummaryMessage, details) { Owner = this }.ShowDialog();
        }
        else
        {
            DialogResult = true;
        }
    }
}
