using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

// نماذج مطابقة لأعمدة الجداول الثلاثة كما أُنشئت بواسطة سكربت توليد البيانات (generate_arabic_data.py)

public class DocumentRow
{
    public int Id { get; set; }
    public string DocumentNumber { get; set; } = default!;
    public string Title { get; set; } = default!;
    public string? Summary { get; set; }
    public string? Content { get; set; }
    public string? DocumentType { get; set; }
    public string? Department { get; set; }
    public string? Author { get; set; }
    public string? Status { get; set; }
    public string? SecurityLevel { get; set; }
    public string? Language { get; set; }
    public int? Pages { get; set; }
    public int? FileSizeKB { get; set; }
    public DateTime? CreatedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }
    public string? Tags { get; set; }
    public string? Keywords { get; set; }
}

public class CorrespondenceRow
{
    public int Id { get; set; }
    public string ReferenceNumber { get; set; } = default!;
    public string Subject { get; set; } = default!;
    public string? Body { get; set; }
    public string? Direction { get; set; }
    public string? Sender { get; set; }
    public string? Receiver { get; set; }
    public string? Priority { get; set; }
    public string? Category { get; set; }
    public string? Status { get; set; }
    public DateTime? ReceivedDate { get; set; }
    public DateTime? DueDate { get; set; }
    public int? AttachmentsCount { get; set; }
    public string? Keywords { get; set; }
}

public class TransactionRow
{
    public int Id { get; set; }
    public string TransactionNumber { get; set; } = default!;
    public string Subject { get; set; } = default!;
    public string? Description { get; set; }
    public string? CurrentDepartment { get; set; }
    public string? CurrentEmployee { get; set; }
    public string? Status { get; set; }
    public string? Priority { get; set; }
    public string? Category { get; set; }
    public string? WorkflowStep { get; set; }
    public decimal? Amount { get; set; }
    public DateTime? StartedDate { get; set; }
    public DateTime? CompletedDate { get; set; }
    public string? Keywords { get; set; }
}

public interface ISqlArchiveRepository
{
    Task<List<DocumentRow>> GetAllDocumentsAsync(CancellationToken ct = default);
    Task<List<CorrespondenceRow>> GetAllCorrespondencesAsync(CancellationToken ct = default);
    Task<List<TransactionRow>> GetAllTransactionsAsync(CancellationToken ct = default);
}

public class SqlArchiveRepository : ISqlArchiveRepository
{
    private readonly string _connectionString;

    public SqlArchiveRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("ArchiveDb")
            ?? throw new InvalidOperationException("سلسلة الاتصال ArchiveDb غير موجودة في appsettings.json");
    }

    private SqlConnection CreateConnection() => new(_connectionString);

    public async Task<List<DocumentRow>> GetAllDocumentsAsync(CancellationToken ct = default)
    {
        using var conn = CreateConnection();
        var rows = await conn.QueryAsync<DocumentRow>(new CommandDefinition(
            "SELECT * FROM dbo.Documents", cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<List<CorrespondenceRow>> GetAllCorrespondencesAsync(CancellationToken ct = default)
    {
        using var conn = CreateConnection();
        var rows = await conn.QueryAsync<CorrespondenceRow>(new CommandDefinition(
            "SELECT * FROM dbo.Correspondences", cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<List<TransactionRow>> GetAllTransactionsAsync(CancellationToken ct = default)
    {
        using var conn = CreateConnection();
        var rows = await conn.QueryAsync<TransactionRow>(new CommandDefinition(
            "SELECT * FROM dbo.Transactions", cancellationToken: ct));
        return rows.ToList();
    }
}
