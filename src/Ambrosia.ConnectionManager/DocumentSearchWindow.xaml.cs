using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Ambrosia.ConnectionManager.Models;
using Ambrosia.ConnectionManager.Services;

namespace Ambrosia.ConnectionManager;

public partial class DocumentSearchWindow : Window
{
    private readonly ConnectionProfile _profile;
    private readonly DocumentSearchService _searchService = new();
    private bool _trustServerCertificateForSession;

    public DocumentSearchWindow(ConnectionProfile profile)
    {
        InitializeComponent();
        _profile = profile;
        ConnectionLabel.Text = $"Σύνδεση: {profile.Server}  •  Βάση: {profile.Database}";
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
        var number = NumberBox.Text.Trim();
        if (number.Length == 0)
        {
            StatusText.Text = "Πληκτρολόγησε αριθμό παραστατικού.";
            NumberBox.Focus();
            return;
        }

        try
        {
            StatusText.Text = "Αναζήτηση στη βάση...";
            ResultsGrid.ItemsSource = null;
            IReadOnlyList<DocumentSearchResult> results;
            try
            {
                results = await _searchService.SearchAsync(_profile, number, trustServerCertificateOverride: _trustServerCertificateForSession ? true : null);
            }
            catch (Exception ex) when (!_profile.TrustServerCertificate && !SqlConnectionTester.TrustServerCertificateForSession && SqlConnectionTester.IsCertificateTrustError(ex))
            {
                var choice = MessageBox.Show(
                    "Ο SQL Server χρησιμοποιεί πιστοποιητικό που δεν αναγνωρίζεται ως έμπιστο από τα Windows.\n\n" +
                    "Θέλεις να επαναληφθεί η αναζήτηση με κρυπτογραφημένη σύνδεση, αλλά χωρίς επαλήθευση της ταυτότητας του πιστοποιητικού;\n\n" +
                    "Η επιλογή θα ισχύσει μόνο για αυτή την αναζήτηση και δεν θα αποθηκευτεί.",
                    "Μη έμπιστο πιστοποιητικό SQL Server",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (choice != MessageBoxResult.Yes)
                    throw;

                _trustServerCertificateForSession = true;
                SqlConnectionTester.ApproveCertificateForSession();
                _profile.TrustServerCertificate = true;
                new ProfileStore().Save(new ProfileStore().Load().Select(p =>
                    string.Equals(p.UdlPath, _profile.UdlPath, StringComparison.OrdinalIgnoreCase)
                        ? _profile
                        : p));
                StatusText.Text = "Επανάληψη αναζήτησης...";
                results = await _searchService.SearchAsync(_profile, number, trustServerCertificateOverride: true);
            }

            ResultsGrid.ItemsSource = results;
            StatusText.Text = results.Count == 0
                ? "Δεν βρέθηκαν αποτελέσματα."
                : $"Βρέθηκαν {results.Count} εγγραφές. Η αναζήτηση περιλαμβάνει ενεργές κινήσεις, ιστορικό και απαντήσεις myDATA.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Η αναζήτηση απέτυχε.";
            MessageBox.Show(ex.Message, "Σφάλμα αναζήτησης", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenRelatedDocuments_Click(object sender, RoutedEventArgs e)
    {
        if (ResultsGrid.SelectedItem is not DocumentSearchResult result)
        {
            MessageBox.Show("Επίλεξε πρώτα ένα παραστατικό από τα αποτελέσματα.", "Σχετικά παραστατικά",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!result.SalesTransPosHdr.HasValue)
        {
            MessageBox.Show(
                "Η συγκεκριμένη εγγραφή δεν διαθέτει POS header. Στην παρούσα έκδοση οι συσχετίσεις έχουν επιβεβαιωθεί μέσω των ενεργών πινάκων POS.",
                "Σχετικά παραστατικά", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var window = new RelatedDocumentsWindow(_profile, result.SalesTransPosHdr.Value) { Owner = this };
        window.OpenDocumentRequested += async documentNumber =>
        {
            NumberBox.Text = documentNumber;
            await SearchAsync();
        };
        window.ShowDialog();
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

        try
        {
            Process.Start(new ProcessStartInfo(result.ProviderLink) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Αδυναμία ανοίγματος συνδέσμου παρόχου",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}