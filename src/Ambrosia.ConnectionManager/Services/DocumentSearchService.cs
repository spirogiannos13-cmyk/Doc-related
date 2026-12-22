using System.Data;
using System.Globalization;
using Ambrosia.ConnectionManager.Models;
using Microsoft.Data.SqlClient;

namespace Ambrosia.ConnectionManager.Services;

public sealed class DocumentSearchService
{
    public async Task<IReadOnlyList<DocumentSearchResult>> SearchAsync(
        ConnectionProfile profile, string number, CancellationToken cancellationToken = default, bool? trustServerCertificateOverride = null)
    {
        if (string.IsNullOrWhiteSpace(number))
            throw new ArgumentException("Πληκτρολόγησε αριθμό παραστατικού.", nameof(number));

        var builder = new SqlConnectionStringBuilder
        {
            DataSource = profile.Server,
            InitialCatalog = profile.Database,
            IntegratedSecurity = profile.IntegratedSecurity,
            Encrypt = profile.Encrypt,
            TrustServerCertificate = trustServerCertificateOverride ?? (profile.TrustServerCertificate || SqlConnectionTester.TrustServerCertificateForSession),
            ConnectTimeout = 8,
            ApplicationName = "Ambrosia Document Explorer"
        };

        if (!profile.IntegratedSecurity)
        {
            builder.UserID = profile.UserName;
            builder.Password = ProfileStore.Unprotect(profile.ProtectedPassword);
        }

        const string sql = """
SET NOCOUNT ON;

SELECT
    COALESCE(nt.NoteTypeDescr, N'Εμπορικό παραστατικό') AS Source,
    CONVERT(nvarchar(100), h.NoteHdrNo) AS DocumentNumber,
    ISNULL(h.NoteHdrSr, N'') AS Series,
    COALESCE(h.NoteHdrIssueDate, h.NoteHdrPrnDate, h.NoteHdrInitDate) AS DocumentDate,
    CONVERT(decimal(19, 2), h.NoteHdrVNetItem) AS NetValue,
    CONVERT(decimal(19, 2), h.NoteHdrVFpaTotal) AS VatValue,
    CONVERT(decimal(19, 2), h.NoteHdrVPayTotal) AS GrossValue,
    CAST(NULL AS nvarchar(100)) AS Mark,
    CAST(NULL AS nvarchar(50)) AS Uid,
    CAST(NULL AS nvarchar(4000)) AS ProviderLink,
    CASE WHEN h.NoteHdrIssued = 1 THEN N'Εκδομένο' ELSE N'Καταχώριση' END AS Status,
    CAST(NULL AS nvarchar(800)) AS ErrorMessage,
    h.NoteHdrOID AS NoteHdrOid,
    CAST(NULL AS int) AS SNoteHdrOid,
    CAST(NULL AS int) AS SalesTransPosHdr
FROM dbo.TblSnNoteHdr AS h
LEFT JOIN dbo.TblSnNoteType AS nt ON nt.NoteTypeOID = h.NoteTypeOID
WHERE CONVERT(nvarchar(100), h.NoteHdrNo) = @number
   OR h.NoteHdrExternalNo = @number


UNION ALL

SELECT
    pos.Source,
    pos.DocumentNumber,
    pos.Series,
    pos.DocumentDate,
    pos.NetValue,
    pos.VatValue,
    pos.GrossValue,
    response.MyDATA_ResponseInvoiceMARK AS Mark,
    COALESCE(response.MyDATA_ResponseInvoiceUID, pos.Uid) AS Uid,
    response.MyDATA_ResponseProviderQRCodeLink AS ProviderLink,
    COALESCE(response.MyDATA_ResponseStatusCode, N'Μη διαβιβασμένο') AS Status,
    response.MyDATA_ResponseErrorMessage AS ErrorMessage,
    CAST(NULL AS int) AS NoteHdrOid,
    response.SNoteHdrOID AS SNoteHdrOid,
    pos.SalesTransPosHdr
FROM (
    SELECT
        COALESCE(MAX(nt.NoteTypeDescr), N'Κίνηση POS') AS Source,
        CONVERT(nvarchar(100), t.SalesTransNoteNo) AS DocumentNumber,
        CONVERT(nvarchar(100), t.SalesTransNoteCode) AS Series,
        t.DocumentDate,
        CONVERT(decimal(19, 2), MAX(t.SalesTransFinNetVal)) AS NetValue,
        CONVERT(decimal(19, 2), MAX(t.SalesTransFinVatVal)) AS VatValue,
        CONVERT(decimal(19, 2), MAX(t.SalesTransFinPayVal)) AS GrossValue,
        CONVERT(nvarchar(50), MAX(t.SalesTransPosUID)) AS Uid,
        t.SalesTransPosHdr
    FROM (
        SELECT
            p.SalesTransPosHdr,
            s.SalesTransOID,
            s.SalesTransNoteNo,
            s.SalesTransNoteCode,
            COALESCE(s.SalesTransRealDate, s.SalesTransInitDate) AS DocumentDate,
            s.SalesTransPosUID,
            s.SalesTransFinNetVal,
            s.SalesTransFinVatVal,
            s.SalesTransFinPayVal
        FROM dbo.TblSnSalesTrans AS s
        INNER JOIN dbo.TblSnSalesTransPos AS p
            ON p.SalesTransOID = s.SalesTransOID
        WHERE s.SalesTransNoteNo = @documentNumber
    ) AS t
    LEFT JOIN dbo.TblSnNoteType AS nt
        ON nt.NoteTypeOID = t.SalesTransNoteCode
    GROUP BY
        t.SalesTransPosHdr,
        t.SalesTransNoteNo,
        t.SalesTransNoteCode,
        t.DocumentDate
) AS pos
OUTER APPLY (
    SELECT TOP (1)
        r.MyDATA_ResponseInvoiceMARK,
        r.MyDATA_ResponseInvoiceUID,
        r.MyDATA_ResponseProviderQRCodeLink,
        r.MyDATA_ResponseStatusCode,
        r.MyDATA_ResponseErrorMessage,
        r.SNoteHdrOID
    FROM dbo.TblSnMyDATA_Response AS r
    WHERE r.MyDATA_ResponseSalesTransPosHdr = pos.SalesTransPosHdr
    ORDER BY r.MyDATA_ResponseOID DESC
) AS response

UNION ALL

SELECT
    pos.Source,
    pos.DocumentNumber,
    pos.Series,
    pos.DocumentDate,
    pos.NetValue,
    pos.VatValue,
    pos.GrossValue,
    response.MyDATA_ResponseInvoiceMARK AS Mark,
    COALESCE(response.MyDATA_ResponseInvoiceUID, pos.Uid) AS Uid,
    response.MyDATA_ResponseProviderQRCodeLink AS ProviderLink,
    COALESCE(response.MyDATA_ResponseStatusCode, N'Μη διαβιβασμένο') AS Status,
    response.MyDATA_ResponseErrorMessage AS ErrorMessage,
    CAST(NULL AS int) AS NoteHdrOid,
    response.SNoteHdrOID AS SNoteHdrOid,
    pos.SalesTransPosHdr
FROM (
    SELECT
        COALESCE(MAX(nt.NoteTypeDescr), N'Κίνηση POS (ιστορικό)') AS Source,
        CONVERT(nvarchar(100), t.SalesTransNoteNo) AS DocumentNumber,
        CONVERT(nvarchar(100), t.SalesTransNoteCode) AS Series,
        t.DocumentDate,
        CONVERT(decimal(19, 2), MAX(t.SalesTransFinNetVal)) AS NetValue,
        CONVERT(decimal(19, 2), MAX(t.SalesTransFinVatVal)) AS VatValue,
        CONVERT(decimal(19, 2), MAX(t.SalesTransFinPayVal)) AS GrossValue,
        CONVERT(nvarchar(50), MAX(t.SalesTransPosUID)) AS Uid,
        t.SalesTransPosHdr
    FROM (
        SELECT
            p.SalesTransPosHdr,
            s.SalesTransOID,
            s.SalesTransNoteNo,
            s.SalesTransNoteCode,
            COALESCE(s.SalesTransRealDate, s.SalesTransInitDate) AS DocumentDate,
            s.SalesTransPosUID,
            s.SalesTransFinNetVal,
            s.SalesTransFinVatVal,
            s.SalesTransFinPayVal
        FROM dbo.TblSnSalesTransHist AS s
        INNER JOIN dbo.TblSnSalesTransPosHist AS p
            ON p.SalesTransOID = s.SalesTransOID
        WHERE s.SalesTransNoteNo = @documentNumber
    ) AS t
    LEFT JOIN dbo.TblSnNoteType AS nt
        ON nt.NoteTypeOID = t.SalesTransNoteCode
    GROUP BY
        t.SalesTransPosHdr,
        t.SalesTransNoteNo,
        t.SalesTransNoteCode,
        t.DocumentDate
) AS pos
OUTER APPLY (
    SELECT TOP (1)
        r.MyDATA_ResponseInvoiceMARK,
        r.MyDATA_ResponseInvoiceUID,
        r.MyDATA_ResponseProviderQRCodeLink,
        r.MyDATA_ResponseStatusCode,
        r.MyDATA_ResponseErrorMessage,
        r.SNoteHdrOID
    FROM dbo.TblSnMyDATA_Response AS r
    WHERE r.MyDATA_ResponseSalesTransPosHdr = pos.SalesTransPosHdr
    ORDER BY r.MyDATA_ResponseOID DESC
) AS response

UNION ALL

SELECT
    CASE WHEN r.SNoteHdrOID IS NOT NULL THEN N'Απόδειξη POS / myDATA'
         ELSE N'Παραστατικό BackOffice / myDATA' END AS Source,
    r.MyDATA_ResponseInvoiceNumber AS DocumentNumber,
    r.MyDATA_ResponseInvoiceSeries AS Series,
    r.MyDATA_ResponseInvoiceDate AS DocumentDate,
    CONVERT(decimal(19, 2), r.MyDATA_ResponseInvoiceNetValue) AS NetValue,
    CONVERT(decimal(19, 2), r.MyDATA_ResponseInvoiceVATValue) AS VatValue,
    CONVERT(decimal(19, 2), r.MyDATA_ResponseInvoiceGrossValue) AS GrossValue,
    r.MyDATA_ResponseInvoiceMARK AS Mark,
    r.MyDATA_ResponseInvoiceUID AS Uid,
    r.MyDATA_ResponseProviderQRCodeLink AS ProviderLink,
    r.MyDATA_ResponseStatusCode AS Status,
    r.MyDATA_ResponseErrorMessage AS ErrorMessage,
    r.NoteHdrOID AS NoteHdrOid,
    r.SNoteHdrOID AS SNoteHdrOid,
    r.MyDATA_ResponseSalesTransPosHdr AS SalesTransPosHdr
FROM dbo.TblSnMyDATA_Response AS r
WHERE r.MyDATA_ResponseInvoiceNumber = @number

   OR r.MyDATA_ResponseInvoiceMARK = @number
   OR r.MyDATA_ResponseInvoiceUID = @number

ORDER BY DocumentDate DESC;
""";

        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 20 };
        command.Parameters.AddWithValue("@number", number.Trim());
        command.Parameters.Add("@documentNumber", SqlDbType.Int).Value =
            int.TryParse(number.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var documentNumber)
                ? documentNumber
                : DBNull.Value;

        var results = new List<DocumentSearchResult>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new DocumentSearchResult
            {
                Source = reader["Source"] as string ?? "",
                DocumentNumber = reader["DocumentNumber"] as string ?? "",
                Series = reader["Series"] as string ?? "",
                DocumentDate = reader["DocumentDate"] == DBNull.Value ? null : Convert.ToDateTime(reader["DocumentDate"]),
                NetValue = reader["NetValue"] == DBNull.Value ? null : Convert.ToDecimal(reader["NetValue"]),
                VatValue = reader["VatValue"] == DBNull.Value ? null : Convert.ToDecimal(reader["VatValue"]),
                GrossValue = reader["GrossValue"] == DBNull.Value ? null : Convert.ToDecimal(reader["GrossValue"]),
                Mark = reader["Mark"] as string,
                Uid = reader["Uid"] as string,
                ProviderLink = reader["ProviderLink"] as string,
                Status = reader["Status"] as string,
                ErrorMessage = reader["ErrorMessage"] as string,
                NoteHdrOid = reader["NoteHdrOid"] == DBNull.Value ? null : Convert.ToInt32(reader["NoteHdrOid"]),
                SNoteHdrOid = reader["SNoteHdrOid"] == DBNull.Value ? null : Convert.ToInt32(reader["SNoteHdrOid"]),
                SalesTransPosHdr = reader["SalesTransPosHdr"] == DBNull.Value ? null : Convert.ToInt32(reader["SalesTransPosHdr"])
            });
        }

        return results;
    }
}