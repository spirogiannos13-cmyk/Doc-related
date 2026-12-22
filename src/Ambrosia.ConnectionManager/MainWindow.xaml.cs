using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using Ambrosia.ConnectionManager.Models;
using Ambrosia.ConnectionManager.Services;
namespace Ambrosia.ConnectionManager;
public partial class MainWindow : Window
{
 private const string UdlDirectory = @"C:\ProgramData\Sunsoft\BackOffice";
 private readonly ProfileStore _store = new();
 private readonly ObservableCollection<ConnectionProfile> _profiles;
 public MainWindow() { InitializeComponent(); _profiles = new(_store.Load()); ProfilesGrid.ItemsSource = _profiles; DiscoverUdlFiles(); }
 private void Discover_Click(object sender, RoutedEventArgs e) => DiscoverUdlFiles();
 private void Browse_Click(object sender, RoutedEventArgs e) {
  var dialog = new OpenFileDialog { Title = "Επιλογή αρχείου UDL", Filter = "Universal Data Link (*.udl)|*.udl", InitialDirectory = Directory.Exists(UdlDirectory) ? UdlDirectory : Environment.GetFolderPath(Environment.SpecialFolder.Desktop) };
  if (dialog.ShowDialog() == true) AddUdl(dialog.FileName);
 }
 private void DiscoverUdlFiles() {
  if (!Directory.Exists(UdlDirectory)) { StatusText.Text = $"Δεν βρέθηκε ο φάκελος {UdlDirectory}. Επίλεξε UDL χειροκίνητα."; return; }
  var files = Directory.GetFiles(UdlDirectory, "*.udl", SearchOption.TopDirectoryOnly);
  foreach (var file in files) AddUdl(file);
  StatusText.Text = files.Length == 0 ? "Δεν βρέθηκαν αρχεία UDL." : $"Εντοπίστηκαν {files.Length} αρχείο(α) UDL.";
 }
 private void AddUdl(string path) {
  try {
   var (profile, password) = UdlReader.Read(path);
   if (!profile.IntegratedSecurity) profile.ProtectedPassword = ProfileStore.Protect(password);
   var old = _profiles.FirstOrDefault(p => string.Equals(p.UdlPath, profile.UdlPath, StringComparison.OrdinalIgnoreCase));
   if (old != null) {
    profile.TrustServerCertificate = old.TrustServerCertificate;
    _profiles.Remove(old);
   }
   _profiles.Add(profile); _store.Save(_profiles); ProfilesGrid.SelectedItem = profile;
  } catch (Exception ex) { MessageBox.Show(ex.Message, "Αδυναμία ανάγνωσης UDL", MessageBoxButton.OK, MessageBoxImage.Warning); }
 }
 private void OpenDocumentSearch_Click(object sender, RoutedEventArgs e) {
  if (ProfilesGrid.SelectedItem is not ConnectionProfile profile) {
   MessageBox.Show("Επίλεξε πρώτα μία σύνδεση SQL Server.", "Αναζήτηση παραστατικών", MessageBoxButton.OK, MessageBoxImage.Information);
   return;
  }
  var window = new DocumentSearchWindow(profile) { Owner = this };
  window.ShowDialog();
 }
 private async void TestConnection_Click(object sender, RoutedEventArgs e) {
  if (ProfilesGrid.SelectedItem is not ConnectionProfile profile) { StatusText.Text = "Επίλεξε πρώτα μία σύνδεση."; return; }
  try {
   StatusText.Text = $"Έλεγχος σύνδεσης με {profile.Server}...";
   try { await SqlConnectionTester.TestAsync(profile); }
   catch (Exception ex) when (!profile.TrustServerCertificate && SqlConnectionTester.IsCertificateTrustError(ex)) {
    var choice = MessageBox.Show(
     "Ο SQL Server παρουσίασε πιστοποιητικό που δεν αναγνωρίζεται ως έμπιστο από τα Windows.\n\nΘέλεις να γίνει δεύτερη προσπάθεια με κρυπτογραφημένη σύνδεση, αλλά χωρίς επαλήθευση της ταυτότητας του πιστοποιητικού;\n\nΗ επιλογή ισχύει μόνο για αυτή τη δοκιμή και δεν αποθηκεύεται.",
     "Μη έμπιστο πιστοποιητικό SQL Server", MessageBoxButton.YesNo, MessageBoxImage.Warning);
    if (choice != MessageBoxResult.Yes) throw;
    StatusText.Text = $"Νέα προσπάθεια σύνδεσης με {profile.Server}...";
    SqlConnectionTester.ApproveCertificateForSession();
    profile.TrustServerCertificate = true;
    _store.Save(_profiles);
    await SqlConnectionTester.TestAsync(profile);
   }
   StatusText.Text = $"Επιτυχής σύνδεση στη βάση {profile.Database}.";
   MessageBox.Show($"Η σύνδεση με τη βάση «{profile.Database}» ήταν επιτυχής. Δεν εκτελέστηκε εντολή αλλαγής δεδομένων.", "Σύνδεση SQL Server", MessageBoxButton.OK, MessageBoxImage.Information);
  } catch (Exception ex) { StatusText.Text = "Αποτυχία σύνδεσης."; MessageBox.Show(ex.Message, "Σφάλμα σύνδεσης SQL Server", MessageBoxButton.OK, MessageBoxImage.Error); }
 }
}