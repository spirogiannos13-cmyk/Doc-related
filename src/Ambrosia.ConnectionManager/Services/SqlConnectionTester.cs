using Microsoft.Data.SqlClient;
using Ambrosia.ConnectionManager.Models;
namespace Ambrosia.ConnectionManager.Services;
public static class SqlConnectionTester
{
 public static bool TrustServerCertificateForSession { get; private set; }
 public static void ApproveCertificateForSession() => TrustServerCertificateForSession = true;
 public static async Task TestAsync(ConnectionProfile profile, CancellationToken token = default, bool? trustServerCertificateOverride = null) {
  var builder = new SqlConnectionStringBuilder {
   DataSource = profile.Server, InitialCatalog = profile.Database, IntegratedSecurity = profile.IntegratedSecurity,
   Encrypt = profile.Encrypt,
   TrustServerCertificate = trustServerCertificateOverride ?? (profile.TrustServerCertificate || TrustServerCertificateForSession),
   ConnectTimeout = 8,
   ApplicationName = "Ambrosia Document Explorer"
  };
  if (!profile.IntegratedSecurity) { builder.UserID = profile.UserName; builder.Password = ProfileStore.Unprotect(profile.ProtectedPassword); }
  await using var connection = new SqlConnection(builder.ConnectionString);
  await connection.OpenAsync(token);
  if (connection.State != System.Data.ConnectionState.Open) throw new InvalidOperationException("Η σύνδεση δεν άνοιξε.");
 }

 public static bool IsCertificateTrustError(Exception exception)
 {
  for (Exception? current = exception; current is not null; current = current.InnerException)
  {
   var message = current.Message;
   if (message.Contains("certificate chain", StringComparison.OrdinalIgnoreCase) ||
       message.Contains("certificate was issued by an authority", StringComparison.OrdinalIgnoreCase) ||
       message.Contains("remote certificate is invalid", StringComparison.OrdinalIgnoreCase) ||
       message.Contains("untrusted root", StringComparison.OrdinalIgnoreCase) ||
       message.Contains("αλυσίδα πιστοποιητικού", StringComparison.OrdinalIgnoreCase) ||
       message.Contains("μη αξιόπιστη αρχή", StringComparison.OrdinalIgnoreCase) ||
       message.Contains("μη έμπιστη αρχή", StringComparison.OrdinalIgnoreCase))
    return true;
  }
  return false;
 }
}