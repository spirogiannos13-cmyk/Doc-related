using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ambrosia.ConnectionManager.Models;
namespace Ambrosia.ConnectionManager.Services;
public sealed class ProfileStore
{
 private readonly string _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmbrosiaDocumentExplorer", "connections.json");
 public List<ConnectionProfile> Load() {
  if (!File.Exists(_path)) return [];
  try { return JsonSerializer.Deserialize<List<ConnectionProfile>>(File.ReadAllText(_path)) ?? []; } catch { return []; }
 }
 public void Save(IEnumerable<ConnectionProfile> profiles) {
  Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
  File.WriteAllText(_path, JsonSerializer.Serialize(profiles, new JsonSerializerOptions { WriteIndented = true }));
 }
 public static string Protect(string value) => string.IsNullOrEmpty(value) ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
 public static string Unprotect(string value) => string.IsNullOrEmpty(value) ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser));
}