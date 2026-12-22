using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Ambrosia.ConnectionManager.Models;
using Ambrosia.ConnectionManager.Services;

namespace Ambrosia.ConnectionManager;

public partial class MainWindow : Window
{
    private const string UdlDirectory = @"C:\ProgramData\Sunsoft\BackOffice";
    private readonly ProfileStore _store = new();
    private readonly DocumentSearchService _searchService = new();
    private readonly RelatedDocumentsService _relatedService = new();
    private ConnectionProfile? _activeProfile;
    private RelatedDocumentNode? _selectedRelatedNode;
    private bool _trustServerCertificateForSession;

    public MainWindow()
    {
        InitializeComponent();
        SetDisconnected("Δεν έχει γίνει σύνδεση. Πάτησε DISCONNECTED για σύνδεση.");
        Loaded += (_, _) => NumberBox.Focus();
    }

    private void SetDisconnected(string message)
    {
        ConnectionButton.Content = "DISCONNECTED";
        ConnectionButton.Background = System.Windows.Media.Brushes.Firebrick;
        ConnectionButton.BorderBrush = System.Windows.Media.Brushes.Firebrick;
        ConnectionInfoText.Text = "Δεν υπάρχει ενεργή σύνδεση";
        StatusText.Text = message;
        SearchStatusText.Text = message;
        _activeProfile = null;
    }

    private void SetConnected(ConnectionProfile profile)
    {
        _activeProfile = profile;
        ConnectionButton.Content = "CONNECTED";
        ConnectionButton.Background = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb(22, 126, 76));
        ConnectionButton.BorderBrush = ConnectionButton.Background;
        ConnectionInfoText.Text = $"Σύνδεση: {profile.Server}  •  Βάση: {profile.Database}";
        StatusText.Text = $"Συνδέθηκε επιτυχώς στη βάση {profile.Database}.";
        SearchStatusText.Text = $"Σύνδεση: {profile.Server}  •  Βάση: {profile.Database}";
    }

    private async void ConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeProfile is not null)
        {
            var confirm = MessageBox.Show("Θέλεις να αποσυνδεθείς από την τρέχουσα βάση;",
                "Αποσύνδεση", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm == MessageBoxResult.Yes)
                SetDisconnected("Έγινε αποσύνδεση.");
            return;
        }

        try
        {
            StatusText.Text = "Εντοπισμός αρχείων UDL...";
            var files = Directory.Exists(UdlDirectory)
                ? Directory.GetFiles(UdlDirectory, "*.udl", SearchOption.TopDirectoryOnly)
                : Array.Empty<string>();

            string? selectedPath = null;
            if (files.Length == 1)
            {
                selectedPath = files[0];
            }
            else
            {
                var dialog = new OpenFileDialog
                {
                    Title = files.Length > 1
                        ? "Υπάρχουν περισσότερα αρχεία UDL — επίλεξε σύνδεση"
                        : "Δεν βρέθηκε UDL στον προκαθορισμένο φάκελο — αναζήτησε αρχείο UDL",
                    Filter = "Universal Data Link (*.udl)|*.udl",
                    InitialDirectory = Directory.Exists(UdlDirectory)
                        ? UdlDirectory
                        : Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                    Multiselect = false
                };
                if (dialog.ShowDialog(this) == true)
                    selectedPath = dialog.FileName;
            }

            if (string.IsNullOrWhiteSpace(selectedPath))
            {
                SetDisconnected("Δεν επιλέχθηκε αρχείο UDL.");
                return;
            }

            var (profile, password) = UdlReader.Read(selectedPath);
            if (!profile.IntegratedSecurity)
                profile.ProtectedPassword = ProfileStore.Protect(password);

            var profiles = _store.Load();
            var existing = profiles.FirstOrDefault(p =>
                string.Equals(p.UdlPath, profile.UdlPath, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
                profile.TrustServerCertificate = existing.TrustServerCertificate;
            profiles.RemoveAll(p => string.Equals(p.UdlPath, profile.UdlPath, StringComparison.OrdinalIgnoreCase));
            profiles.Add(profile);
            _store.Save(profiles);

            StatusText.Text = $"Έλεγχος σύνδεσης με {profile.Server}...";
            try
            {
                await SqlConnectionTester.TestAsync(profile,
                    trustServerCertificateOverride: _trustServerCertificateForSession ? true : null);
            }
            catch (Exception ex) when (!profile.TrustServerCertificate &&
                !SqlConnectionTester.TrustServerCertificateForSession &&
                SqlConnectionTester.IsCertificateTrustError(ex))
            {
                var choice = MessageBox.Show(
                    "Ο SQL Server χρησιμοποιεί πιστοποιητικό που δεν αναγνωρίζεται ως έμπιστο από τα Windows.\n\n" +
                    "Θέλεις να γίνει νέα κρυπτογραφημένη προσπάθεια χωρίς επαλήθευση της ταυτότητας του πιστοποιητικού;\n\n" +
                    "Η επιλογή ισχύει μόνο για αυτή τη συνεδρία.",
                    "Μη έμπιστο πιστοποιητικό SQL Server",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (choice != MessageBoxResult.Yes)
                    throw;
                _trustServerCertificateForSession = true;
                SqlConnectionTester.ApproveCertificateForSession();
                await SqlConnectionTester.TestAsync(profile, trustServerCertificateOverride: true);
            }

            SetConnected(profile);
        }
        catch (Exception ex)
        {
            SetDisconnected("Η σύνδεση απέτυχε.");
            MessageBox.Show(ex.Message, "Αποτυχία σύνδεσης", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Search_Click(object sender, RoutedEventArgs e) => await SearchAsync();

    private async void NumberBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await SearchAsync();
        }
    }

    private async Task SearchAsync()
    {
        if (_activeProfile is null)
        {
            StatusText.Text = "Πρέπει πρώτα να συνδεθείς σε βάση δεδομένων.";
            SearchStatusText.Text = StatusText.Text;
            return;
        }

        var number = NumberBox.Text.Trim();
        if (number.Length == 0)
        {
            StatusText.Text = "Πληκτρολόγησε αριθμό, σειρά, MARK ή UID.";
            SearchStatusText.Text = StatusText.Text;
            NumberBox.Focus();
            return;
        }

        try
        {
            StatusText.Text = "Αναζήτηση στη βάση...";
            SearchStatusText.Text = StatusText.Text;
            ResultsGrid.ItemsSource = null;
            var results = await _searchService.SearchAsync(_activeProfile, number,
                trustServerCertificateOverride: _trustServerCertificateForSession ? true : null);
            ResultsGrid.ItemsSource = results;
            StatusText.Text = results.Count == 0
                ? "Δεν βρέθηκαν αποτελέσματα."
                : $"Βρέθηκαν {results.Count} εγγραφές.";
            SearchStatusText.Text = StatusText.Text;
        }
        catch (Exception ex)
        {
            StatusText.Text = "Η αναζήτηση απέτυχε.";
            SearchStatusText.Text = StatusText.Text;
            MessageBox.Show(ex.Message, "Σφάλμα αναζήτησης", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ResultsGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ResultsGrid.SelectedItem is DocumentSearchResult)
            await OpenRelatedDocumentsAsync();
    }

    private async void OpenRelatedDocuments_Click(object sender, RoutedEventArgs e) =>
        await OpenRelatedDocumentsAsync();

    private async Task OpenRelatedDocumentsAsync()
    {
        if (_activeProfile is null || ResultsGrid.SelectedItem is not DocumentSearchResult result)
        {
            StatusText.Text = "Συνδέσου και επίλεξε πρώτα ένα παραστατικό.";
            return;
        }
        if (!result.SalesTransPosHdr.HasValue)
        {
            MessageBox.Show("Η επιλεγμένη εγγραφή δεν διαθέτει POS header. Οι επιβεβαιωμένες συσχετίσεις αυτής της έκδοσης αφορούν ενεργές κινήσεις POS.",
                "Σχετικά παραστατικά", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            StatusText.Text = "Φόρτωση σχετικών παραστατικών...";
            var graph = await _relatedService.GetGraphAsync(_activeProfile, result.SalesTransPosHdr.Value,
                trustServerCertificateOverride: _trustServerCertificateForSession ? true : null);
            RelationsTree.ItemsSource = new[] { graph.Root };
            RelatedSummaryText.Text = $"Προηγούμενα: {graph.PreviousCount}  •  Επόμενα: {graph.NextCount}";
            RelatedStatusText.Text = "Επίλεξε παραστατικό από την αλυσίδα για να δεις τις λεπτομέρειές του.";
            _selectedRelatedNode = graph.Root;
            ShowRelatedDetails(graph.Root);
            SearchView.Visibility = Visibility.Collapsed;
            RelatedView.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            StatusText.Text = "Αδυναμία φόρτωσης συσχετίσεων.";
            MessageBox.Show(ex.Message, "Σχετικά παραστατικά", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RelationsTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is RelatedDocumentNode node && node.HeaderId.HasValue)
        {
            _selectedRelatedNode = node;
            ShowRelatedDetails(node);
        }
    }

    private void ShowRelatedDetails(RelatedDocumentNode node)
    {
        DetailTypeText.Text = node.DocumentType;
        DetailSubtitleText.Text = node.Direction;
        DetailNumberText.Text = node.DocumentNumber;
        DetailHeaderText.Text = node.HeaderId?.ToString() ?? "—";
        DetailDateText.Text = node.DocumentDate?.ToString("dd/MM/yyyy HH:mm") ?? "—";
        DetailNetText.Text = node.NetValue.HasValue ? $"{node.NetValue.Value:N2} €" : "—";
        DetailVatText.Text = node.VatValue.HasValue ? $"{node.VatValue.Value:N2} €" : "—";
        DetailTotalText.Text = node.GrossValue.HasValue ? $"{node.GrossValue.Value:N2} €" : "—";
        DetailMarkText.Text = string.IsNullOrWhiteSpace(node.Mark) ? "Δεν υπάρχει MARK" : node.Mark;
        DetailStatusText.Text = string.IsNullOrWhiteSpace(node.Status) ? "Άγνωστη κατάσταση" : node.Status;
    }

    private async void RelationsTree_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_selectedRelatedNode is not null && _selectedRelatedNode.HeaderId.HasValue)
            await OpenRelatedDocumentAsync();
    }

    private async void OpenRelatedInSearch_Click(object sender, RoutedEventArgs e) =>
        await OpenRelatedDocumentAsync();

    private async Task OpenRelatedDocumentAsync()
    {
        if (_selectedRelatedNode is null || !_selectedRelatedNode.HeaderId.HasValue)
            return;
        NumberBox.Text = _selectedRelatedNode.DocumentNumber;
        BackToSearch();
        await SearchAsync();
    }

    private void BackToSearch_Click(object sender, RoutedEventArgs e) => BackToSearch();

    private void BackToSearch()
    {
        RelatedView.Visibility = Visibility.Collapsed;
        SearchView.Visibility = Visibility.Visible;
    }

    private void OpenProvider_Click(object sender, RoutedEventArgs e)
    {
        if (ResultsGrid.SelectedItem is not DocumentSearchResult result ||
            string.IsNullOrWhiteSpace(result.ProviderLink))
        {
            MessageBox.Show("Δεν υπάρχει σύνδεσμος παρόχου για την επιλεγμένη εγγραφή.",
                "Σύνδεσμος παρόχου", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try { Process.Start(new ProcessStartInfo(result.ProviderLink) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Αδυναμία ανοίγματος συνδέσμου", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}