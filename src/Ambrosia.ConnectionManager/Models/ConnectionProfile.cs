namespace Ambrosia.ConnectionManager.Models;
public sealed class ConnectionProfile
{
 public string Name { get; set; } = "";
 public string UdlPath { get; set; } = "";
 public string Server { get; set; } = "";
 public string Database { get; set; } = "";
 public string Provider { get; set; } = "";
 public bool IntegratedSecurity { get; set; }
 public string UserName { get; set; } = "";
 public string ProtectedPassword { get; set; } = "";
 public bool Encrypt { get; set; } = true;
 public bool TrustServerCertificate { get; set; }
 public string AuthLabel => IntegratedSecurity ? "Windows" : "SQL Server";
}