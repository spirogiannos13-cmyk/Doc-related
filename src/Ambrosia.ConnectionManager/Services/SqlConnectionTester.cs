using Microsoft.Data.SqlClient;
using Ambrosia.ConnectionManager.Models;
namespace Ambrosia.ConnectionManager.Services;
public static class SqlConnectionTester
{
 public static async Task TestAsync(ConnectionProfile profile, CancellationToken token = default) {
  var builder = new SqlConnectionStringBuilder {
   DataSource = profile.Server, InitialCatalog = profile.Database, IntegratedSecurity = profile.IntegratedSecurity,
   Encrypt = profile.Encrypt, TrustServerCertificate = profile.TrustServerCertificate, ConnectTimeout = 8,
   ApplicationName = "Ambrosia Document Explorer"
  };
  if (!profile.IntegratedSecurity) { builder.UserID = profile.UserName; builder.Password = ProfileStore.Unprotect(profile.ProtectedPassword); }
  await using var connection = new SqlConnection(builder.ConnectionString);
  await connection.OpenAsync(token);
  if (connection.State != System.Data.ConnectionState.Open) throw new InvalidOperationException("Η σύνδεση δεν άνοιξε.");
 }
}