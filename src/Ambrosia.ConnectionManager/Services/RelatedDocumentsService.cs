using System.Data;
using System.Globalization;
using Ambrosia.ConnectionManager.Models;
using Microsoft.Data.SqlClient;

namespace Ambrosia.ConnectionManager.Services;

public sealed class RelatedDocumentsService
{
    public async Task<RelatedDocumentsGraph> GetGraphAsync(
        ConnectionProfile profile,
        int selectedHeader,
        CancellationToken cancellationToken = default,
        bool? trustServerCertificateOverride = null)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = profile.Server,
            InitialCatalog = profile.Database,
            IntegratedSecurity = profile.IntegratedSecurity,
            Encrypt = profile.Encrypt,
            TrustServerCertificate = trustServerCertificateOverride ??
                (profile.TrustServerCertificate || SqlConnectionTester.TrustServerCertificateForSession),
            ConnectTimeout = 8,
            ApplicationName = "Ambrosia Document Explorer"
        };

        if (!profile.IntegratedSecurity)
        {
            builder.UserID = profile.UserName;
            builder.Password = ProfileStore.Unprotect(profile.ProtectedPassword);
        }

        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        const string relationsSql = """
SELECT DISTINCT
    previousRow.SalesTransPosHdr AS PreviousHeader,
    nextRow.SalesTransPosHdr AS NextHeader
FROM dbo.TblSnSalesTransPos AS previousRow
INNER JOIN dbo.TblSnSalesTransPos AS nextRow
    ON nextRow.SalesTransPosRelOID = previousRow.SalesTransOID
WHERE ISNULL(nextRow.SalesTransPosRelOID, 0) <> 0
  AND previousRow.SalesTransPosHdr <> nextRow.SalesTransPosHdr;
""";

        var edges = new List<(int Previous, int Next)>();
        await using (var command = new SqlCommand(relationsSql, connection) { CommandTimeout = 20 })
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                if (reader.IsDBNull(0) || reader.IsDBNull(1))
                    continue;

                edges.Add((reader.GetInt32(0), reader.GetInt32(1)));
            }
        }

        var reachable = new HashSet<int> { selectedHeader };
        var queue = new Queue<int>();
        queue.Enqueue(selectedHeader);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var edge in edges)
            {
                var neighbour = edge.Previous == current ? edge.Next :
                    edge.Next == current ? edge.Previous : (int?)null;

                if (neighbour.HasValue && reachable.Add(neighbour.Value))
                    queue.Enqueue(neighbour.Value);
            }
        }

        var parameters = reachable.Select((_, index) => $"@header{index}").ToArray();
        var headerIds = reachable.ToArray();
        var metadataSql = $"""
SELECT
    p.SalesTransPosHdr AS HeaderId,
    CONVERT(nvarchar(100), MAX(t.SalesTransNoteNo)) AS DocumentNumber,
    CONVERT(nvarchar(30), MAX(t.SalesTransNoteCode)) AS TypeCode,
    COALESCE(MAX(nt.NoteTypeDescr), N'Παραστατικό POS') AS DocumentType,
    MAX(COALESCE(t.SalesTransRealDate, t.SalesTransInitDate)) AS DocumentDate,
    CONVERT(decimal(19, 2), MAX(t.SalesTransFinNetVal)) AS NetValue,
    CONVERT(decimal(19, 2), MAX(t.SalesTransFinVatVal)) AS VatValue,
    CONVERT(decimal(19, 2), MAX(t.SalesTransFinPayVal)) AS GrossValue,
    response.MyDATA_ResponseInvoiceMARK AS Mark,
    COALESCE(response.MyDATA_ResponseStatusCode, N'Μη διαβιβασμένο') AS Status
FROM dbo.TblSnSalesTransPos AS p
INNER JOIN dbo.TblSnSalesTrans AS t
    ON t.SalesTransOID = p.SalesTransOID
LEFT JOIN dbo.TblSnNoteType AS nt
    ON nt.NoteTypeOID = t.SalesTransNoteCode
OUTER APPLY (
    SELECT TOP (1)
        r.MyDATA_ResponseInvoiceMARK,
        r.MyDATA_ResponseStatusCode
    FROM dbo.TblSnMyDATA_Response AS r
    WHERE r.MyDATA_ResponseSalesTransPosHdr = p.SalesTransPosHdr
    ORDER BY r.MyDATA_ResponseOID DESC
) AS response
WHERE p.SalesTransPosHdr IN ({string.Join(", ", parameters)})
GROUP BY p.SalesTransPosHdr, response.MyDATA_ResponseInvoiceMARK, response.MyDATA_ResponseStatusCode;
""";

        var documents = new Dictionary<int, RelatedDocumentInfo>();
        await using (var command = new SqlCommand(metadataSql, connection) { CommandTimeout = 20 })
        {
            for (var i = 0; i < headerIds.Length; i++)
                command.Parameters.Add(parameters[i], SqlDbType.Int).Value = headerIds[i];

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetInt32(reader.GetOrdinal("HeaderId"));
                documents[id] = new RelatedDocumentInfo
                {
                    HeaderId = id,
                    DocumentNumber = reader["DocumentNumber"] as string ?? "",
                    TypeCode = reader["TypeCode"] as string ?? "",
                    DocumentType = reader["DocumentType"] as string ?? "Παραστατικό POS",
                    DocumentDate = reader["DocumentDate"] == DBNull.Value
                        ? null
                        : Convert.ToDateTime(reader["DocumentDate"], CultureInfo.InvariantCulture),
                    NetValue = reader["NetValue"] == DBNull.Value ? null : Convert.ToDecimal(reader["NetValue"], CultureInfo.InvariantCulture),
                    VatValue = reader["VatValue"] == DBNull.Value ? null : Convert.ToDecimal(reader["VatValue"], CultureInfo.InvariantCulture),
                    GrossValue = reader["GrossValue"] == DBNull.Value ? null : Convert.ToDecimal(reader["GrossValue"], CultureInfo.InvariantCulture),
                    Mark = reader["Mark"] as string,
                    Status = reader["Status"] as string
                };
            }
        }

        if (!documents.TryGetValue(selectedHeader, out var rootInfo))
            throw new InvalidOperationException("Δεν βρέθηκαν στοιχεία για το επιλεγμένο παραστατικό POS.");

        var root = CreateNode(rootInfo, "Επιλεγμένο παραστατικό");
        var previousGroup = new RelatedDocumentNode { Title = "Προηγούμενα παραστατικά", IsGroup = true };
        var nextGroup = new RelatedDocumentNode { Title = "Επόμενα παραστατικά", IsGroup = true };

        foreach (var edge in edges.Where(e => e.Next == selectedHeader))
            if (documents.TryGetValue(edge.Previous, out var info))
                previousGroup.Children.Add(BuildBranch(info, edges, documents, walkToPrevious: true, new HashSet<int> { selectedHeader, info.HeaderId }, 1));

        foreach (var edge in edges.Where(e => e.Previous == selectedHeader))
            if (documents.TryGetValue(edge.Next, out var info))
                nextGroup.Children.Add(BuildBranch(info, edges, documents, walkToPrevious: false, new HashSet<int> { selectedHeader, info.HeaderId }, 1));

        foreach (var node in previousGroup.Children)
            root.Children.Add(node);
        foreach (var node in nextGroup.Children)
            root.Children.Add(node);

        return new RelatedDocumentsGraph
        {
            Root = root,
            PreviousCount = CountNodes(previousGroup),
            NextCount = CountNodes(nextGroup)
        };
    }

    private static RelatedDocumentNode BuildBranch(
        RelatedDocumentInfo info,
        IReadOnlyList<(int Previous, int Next)> edges,
        IReadOnlyDictionary<int, RelatedDocumentInfo> documents,
        bool walkToPrevious,
        HashSet<int> path,
        int depth)
    {
        var node = CreateNode(info, walkToPrevious ? "Προηγούμενο" : "Επόμενο");
        if (depth >= 50)
            return node;

        var relatedIds = walkToPrevious
            ? edges.Where(e => e.Next == info.HeaderId).Select(e => e.Previous)
            : edges.Where(e => e.Previous == info.HeaderId).Select(e => e.Next);

        foreach (var relatedId in relatedIds.Distinct())
        {
            if (path.Contains(relatedId) || !documents.TryGetValue(relatedId, out var relatedInfo))
                continue;

            var nextPath = new HashSet<int>(path) { relatedId };
            node.Children.Add(BuildBranch(relatedInfo, edges, documents, walkToPrevious, nextPath, depth + 1));
        }

        return node;
    }

    private static RelatedDocumentNode CreateNode(RelatedDocumentInfo info, string direction)
    {
        var date = info.DocumentDate?.ToString("dd/MM/yyyy HH:mm") ?? "Χωρίς ημερομηνία";
        return new RelatedDocumentNode
        {
            HeaderId = info.HeaderId,
            DocumentNumber = info.DocumentNumber,
            DocumentType = info.DocumentType,
            Direction = direction,
            Title = $"{info.DocumentType} • Αρ. {info.DocumentNumber} • {date} • Header {info.HeaderId}",
            Subtitle = $"Αρ. {info.DocumentNumber}  •  {date}  •  Header {info.HeaderId}",
            FinancialSummary = $"Καθαρή: {FormatAmount(info.NetValue)}  |  ΦΠΑ: {FormatAmount(info.VatValue)}  |  Σύνολο: {FormatAmount(info.GrossValue)}",
            NetValue = info.NetValue,
            VatValue = info.VatValue,
            GrossValue = info.GrossValue,
            Mark = info.Mark,
            Status = info.Status ?? "Άγνωστη κατάσταση"
        };
    }

    private static int CountNodes(RelatedDocumentNode node) =>
        node.Children.Sum(child => 1 + CountNodes(child));

    private static string FormatAmount(decimal? value) =>
        value.HasValue ? $"{value.Value:N2} €" : "—";

    private sealed class RelatedDocumentInfo
    {
        public int HeaderId { get; init; }
        public string DocumentNumber { get; init; } = "";
        public string TypeCode { get; init; } = "";
        public string DocumentType { get; init; } = "";
        public DateTime? DocumentDate { get; init; }
        public decimal? NetValue { get; init; }
        public decimal? VatValue { get; init; }
        public decimal? GrossValue { get; init; }
        public string? Mark { get; init; }
        public string? Status { get; init; }
    }
}

public sealed class RelatedDocumentsGraph
{
    public RelatedDocumentNode Root { get; init; } = new();
    public int PreviousCount { get; init; }
    public int NextCount { get; init; }
}

public sealed class RelatedDocumentNode
{
    public int? HeaderId { get; init; }
    public string DocumentNumber { get; init; } = "";
    public string DocumentType { get; init; } = "";
    public string Direction { get; init; } = "";
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string FinancialSummary { get; init; } = "";
    public DateTime? DocumentDate { get; init; }
    public decimal? NetValue { get; init; }
    public decimal? VatValue { get; init; }
    public decimal? GrossValue { get; init; }
    public string? Mark { get; init; }
    public string Status { get; init; } = "";
    public bool IsGroup { get; init; }
    public List<RelatedDocumentNode> Children { get; } = new();
}
