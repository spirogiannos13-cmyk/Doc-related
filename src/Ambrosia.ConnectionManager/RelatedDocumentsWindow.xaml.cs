using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Ambrosia.ConnectionManager.Models;
using Ambrosia.ConnectionManager.Services;

namespace Ambrosia.ConnectionManager;

public partial class RelatedDocumentsWindow : Window
{
    private readonly ConnectionProfile _profile;
    private readonly int _selectedHeader;
    private readonly RelatedDocumentsService _service = new();

    public event Action<string>? OpenDocumentRequested;

    public RelatedDocumentsWindow(ConnectionProfile profile, int selectedHeader)
    {
        InitializeComponent();
        _profile = profile;
        _selectedHeader = selectedHeader;
        Loaded += async (_, _) => await LoadGraphAsync();
    }

    private async Task LoadGraphAsync()
    {
        try
        {
            SummaryText.Text = $"Αναζήτηση σχέσεων για POS header {_selectedHeader}...";
            var graph = await _service.GetGraphAsync(_profile, _selectedHeader);
            RelationsTree.ItemsSource = new[] { graph.Root };
            SummaryText.Text = $"Προηγούμενα: {graph.PreviousCount} • Επόμενα: {graph.NextCount}";
            StatusText.Text = graph.PreviousCount + graph.NextCount == 0
                ? "Δεν βρέθηκαν συσχετισμένα παραστατικά."
                : "Επίλεξε παραστατικό και πάτησε «Άνοιγμα στην αναζήτηση» ή κάνε διπλό κλικ.";
            if (RelationsTree.Items.Count > 0)
                RelationsTree.ExpandSubtree(RelationsTree.Items[0]);
        }
        catch (Exception ex)
        {
            SummaryText.Text = "Αδυναμία φόρτωσης συσχετίσεων.";
            MessageBox.Show(ex.Message, "Σχετικά παραστατικά", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RelationsTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is RelatedDocumentNode node && node.HeaderId.HasValue)
            StatusText.Text = $"Επιλεγμένο: {node.DocumentType} — αριθμός {node.DocumentNumber} (Header {node.HeaderId}).";
    }

    private void RelationsTree_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelected();

    private void OpenSelected_Click(object sender, RoutedEventArgs e) => OpenSelected();

    private void OpenSelected()
    {
        if (RelationsTree.SelectedItem is not RelatedDocumentNode node ||
            !node.HeaderId.HasValue || node.HeaderId.Value == _selectedHeader ||
            string.IsNullOrWhiteSpace(node.DocumentNumber))
        {
            StatusText.Text = "Επίλεξε ένα προηγούμενο ή επόμενο παραστατικό.";
            return;
        }

        OpenDocumentRequested?.Invoke(node.DocumentNumber);
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}