namespace Ambrosia.ConnectionManager.Models;

public sealed class DocumentSearchResult
{
    public string Source { get; init; } = "";
    public string DocumentNumber { get; init; } = "";
    public string Series { get; init; } = "";
    public DateTime? DocumentDate { get; init; }
    public decimal? NetValue { get; init; }
    public decimal? VatValue { get; init; }
    public decimal? GrossValue { get; init; }
    public string? Mark { get; init; }
    public string? Uid { get; init; }
    public string? ProviderLink { get; init; }
    public string? Status { get; init; }
    public string? ErrorMessage { get; init; }
    public int? NoteHdrOid { get; init; }
    public int? SNoteHdrOid { get; init; }
    public int? SalesTransPosHdr { get; init; }
}