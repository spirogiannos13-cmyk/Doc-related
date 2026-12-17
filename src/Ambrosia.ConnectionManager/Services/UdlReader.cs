using System;
using System.IO;
using System.Linq;
using System.Data.Common;
using Ambrosia.ConnectionManager.Models;
namespace Ambrosia.ConnectionManager.Services;
public static class UdlReader
{
 public static (ConnectionProfile Profile, string Password) Read(string path)
 {
  if (!File.Exists(path)) throw new FileNotFoundException("Δεν βρέθηκε το αρχείο UDL.", path);
  var line = File.ReadAllLines(path).Select(x => x.Trim()).FirstOrDefault(x => x.Contains('=') && !x.StartsWith(';'));
  if (string.IsNullOrWhiteSpace(line)) throw new InvalidDataException("Το UDL δεν περιέχει αναγνώσιμη γραμμή σύνδεσης.");
  var values = new DbConnectionStringBuilder { ConnectionString = line };
  string Get(params string[] keys) { foreach (var key in keys) if (values.TryGetValue(key, out var value)) return Convert.ToString(value) ?? ""; return ""; }
  bool IsTrue(string value) => new[] { "true", "yes", "sspi", "1" }.Contains(value, StringComparer.OrdinalIgnoreCase);
  var provider = Get("Provider");
  if (!provider.Contains("SQL", StringComparison.OrdinalIgnoreCase) && !provider.Contains("MSOLEDB", StringComparison.OrdinalIgnoreCase))
   throw new NotSupportedException($"Μη υποστηριζόμενος provider: {provider}");
  var profile = new ConnectionProfile {
   Name = Path.GetFileNameWithoutExtension(path), UdlPath = path, Provider = provider,
   Server = Get("Data Source", "Server", "Address", "Addr", "Network Address"),
   Database = Get("Initial Catalog", "Database"),
   IntegratedSecurity = IsTrue(Get("Integrated Security", "Trusted_Connection")),
   UserName = Get("User ID", "UID", "User"),
   Encrypt = !values.ContainsKey("Encrypt") || IsTrue(Get("Encrypt")),
   TrustServerCertificate = IsTrue(Get("Trust Server Certificate", "TrustServerCertificate"))
  };
  if (string.IsNullOrWhiteSpace(profile.Server) || string.IsNullOrWhiteSpace(profile.Database))
   throw new InvalidDataException("Το UDL δεν περιλαμβάνει SQL Server και βάση δεδομένων.");
  return (profile, Get("Password", "PWD"));
 }
}