using System.Data;
using Microsoft.Data.SqlClient;

namespace TAPortal.Web.Services.TaxInvoices;

public enum TaxPortalLoginOutcome { Ready, NoAccount, NoPassword, AuditUnavailable }

public sealed record TaxPortalLoginSecret(TaxPortalLoginOutcome Outcome, Guid AccountId, string? Username, byte[]? PasswordCipher);

public sealed record TaxInvoiceUpsertResult(int Inserted, int Updated);

// Tables of migration 078 plus a read of the customer's EINVOICE_PORTAL account (migration 013). Every call is scoped by
// the customer id from the route. The password leaves dbo.CustomerSystemAccounts only as ciphertext, and only after a
// durable TAX_INVOICE_PORTAL_LOGIN audit row; it is never stored anywhere else.
public interface ITaxInvoiceStore
{
    Task<TaxPortalAccount?> GetPortalAccountAsync(Guid customerId);
    Task<TaxPortalLoginSecret> ReadLoginSecretAsync(Guid customerId, Guid actor, string? ip);
    Task<TaxInvoiceUpsertResult> UpsertAsync(Guid customerId, IReadOnlyList<TaxInvoiceRecord> invoices);
    Task<IReadOnlyList<TaxInvoiceRow>> ListAsync(Guid customerId, TaxInvoiceFilter filter, int max);
    Task<IReadOnlyList<TaxInvoiceRow>> MissingXmlAsync(Guid customerId, DateOnly from, DateOnly to, int max);
    Task SaveXmlAsync(Guid customerId, Guid invoiceId, GdtXmlFile file);
    Task SaveXmlErrorAsync(Guid customerId, Guid invoiceId, string error);
    Task<GdtXmlFile?> GetXmlAsync(Guid customerId, Guid invoiceId);
    // XML files of the period (newest first), for one ZIP download; Direction null = both.
    Task<IReadOnlyList<(TaxInvoiceRow Row, byte[] Xml)>> XmlFilesAsync(Guid customerId, string? direction, DateOnly from, DateOnly to, int max);
    Task<Guid> StartSyncAsync(Guid customerId, DateOnly from, DateOnly to, string directions, Guid actor);
    Task FinishSyncAsync(Guid syncId, string status, int received, int inserted, int xml, string? message);
    Task<IReadOnlyList<TaxInvoiceSyncRow>> RecentSyncsAsync(Guid customerId, int max);
    Task<IReadOnlyList<TaxInvoiceCustomerSummary>> OverviewAsync();
}

public static class TaxInvoiceSql
{
    public const string PortalAccount = """
SELECT TOP 1 Id,Username,CAST(CASE WHEN PasswordCipher IS NULL THEN 0 ELSE 1 END AS bit),Status
FROM dbo.CustomerSystemAccounts WHERE CustomerId=@customer AND SystemType='EINVOICE_PORTAL' AND IsDeleted=0
ORDER BY CASE WHEN Status='ACTIVE' THEN 0 ELSE 1 END,SortOrder,CreatedAt;
""";

    public const string LoginSecret = """
SELECT TOP 1 Id,Username,PasswordCipher FROM dbo.CustomerSystemAccounts
WHERE CustomerId=@customer AND SystemType='EINVOICE_PORTAL' AND IsDeleted=0
ORDER BY CASE WHEN Status='ACTIVE' THEN 0 ELSE 1 END,SortOrder,CreatedAt;
""";

    private const string KeyWhere = "CustomerId=@customer AND Direction=@Direction AND SellerTaxCode=@SellerTaxCode AND TemplateCode=@TemplateCode AND Series=@Series AND Number=@Number";

    public const string Update = "UPDATE dbo.CustomerTaxInvoices SET SellerName=@SellerName,BuyerTaxCode=@BuyerTaxCode,BuyerName=@BuyerName,InvoiceDate=@InvoiceDate,"
        + "AmountBeforeTax=@AmountBeforeTax,TaxAmount=@TaxAmount,TotalAmount=@TotalAmount,Currency=@Currency,Status=@Status,ProcessStatus=@ProcessStatus,RawJson=@RawJson,Source=@Source,"
        + "LastSyncedAt=SYSUTCDATETIME() WHERE " + KeyWhere + ";";

    public const string Insert = "INSERT dbo.CustomerTaxInvoices(CustomerId,Direction,SellerTaxCode,SellerName,BuyerTaxCode,BuyerName,TemplateCode,Series,Number,InvoiceDate,"
        + "AmountBeforeTax,TaxAmount,TotalAmount,Currency,Status,ProcessStatus,RawJson,Source) SELECT @customer,@Direction,@SellerTaxCode,@SellerName,@BuyerTaxCode,@BuyerName,"
        + "@TemplateCode,@Series,@Number,@InvoiceDate,@AmountBeforeTax,@TaxAmount,@TotalAmount,@Currency,@Status,@ProcessStatus,@RawJson,@Source"
        // Two runs for the same customer at once: the second one finds the row and counts it as updated instead of failing on UQ_CTI_Invoice.
        + " WHERE NOT EXISTS (SELECT 1 FROM dbo.CustomerTaxInvoices WITH (UPDLOCK, HOLDLOCK) WHERE " + KeyWhere + ");";

    public const string RowColumns = "i.Id,i.Direction,i.SellerTaxCode,i.SellerName,i.BuyerTaxCode,i.BuyerName,i.TemplateCode,i.Series,i.Number,i.InvoiceDate,"
        + "i.AmountBeforeTax,i.TaxAmount,i.TotalAmount,i.Currency,i.Status,i.ProcessStatus,CAST(CASE WHEN i.XmlContent IS NULL THEN 0 ELSE 1 END AS bit),i.XmlError,i.LastSyncedAt,i.Source";

    public const string List = "SELECT TOP (@max) " + RowColumns + " FROM dbo.CustomerTaxInvoices i WHERE i.CustomerId=@customer AND i.InvoiceDate BETWEEN @from AND @to"
        + " AND (@direction IS NULL OR i.Direction=@direction) AND (@problems=0 OR " + TaxInvoiceCheck.ProblemSql + ")"
        + " ORDER BY i.InvoiceDate DESC,i.Direction,i.SellerTaxCode,i.TemplateCode,i.Series,i.Number DESC;";

    public const string MissingXml = "SELECT TOP (@max) " + RowColumns + " FROM dbo.CustomerTaxInvoices i WHERE i.CustomerId=@customer AND i.InvoiceDate BETWEEN @from AND @to"
        + " AND i.XmlContent IS NULL AND i.XmlError IS NULL ORDER BY i.InvoiceDate DESC;";

    public const string SaveXml = "UPDATE dbo.CustomerTaxInvoices SET XmlContent=@xml,XmlFileName=@name,XmlDownloadedAt=SYSUTCDATETIME(),XmlError=NULL WHERE Id=@id AND CustomerId=@customer;";
    public const string SaveXmlError = "UPDATE dbo.CustomerTaxInvoices SET XmlError=@error WHERE Id=@id AND CustomerId=@customer AND XmlContent IS NULL;";
    public const string GetXml = "SELECT XmlFileName,XmlContent FROM dbo.CustomerTaxInvoices WHERE Id=@id AND CustomerId=@customer AND XmlContent IS NOT NULL;";

    public const string XmlFiles = "SELECT TOP (@max) " + RowColumns + ",i.XmlContent FROM dbo.CustomerTaxInvoices i WHERE i.CustomerId=@customer AND i.InvoiceDate BETWEEN @from AND @to"
        + " AND (@direction IS NULL OR i.Direction=@direction) AND i.XmlContent IS NOT NULL ORDER BY i.InvoiceDate DESC;";

    public const string StartSync = "INSERT dbo.CustomerTaxInvoiceSyncs(Id,CustomerId,FromDate,ToDate,Directions,ActorId) VALUES(@id,@customer,@from,@to,@directions,@actor);";
    public const string FinishSync = "UPDATE dbo.CustomerTaxInvoiceSyncs SET FinishedAt=SYSUTCDATETIME(),Status=@status,ReceivedCount=@received,NewCount=@inserted,XmlCount=@xml,Message=@message WHERE Id=@id;";

    public const string RecentSyncs = """
SELECT TOP (@max) s.Id,s.FromDate,s.ToDate,s.Directions,s.StartedAt,s.FinishedAt,s.Status,s.ReceivedCount,s.NewCount,s.XmlCount,s.Message,COALESCE(u.DisplayName,u.Username)
FROM dbo.CustomerTaxInvoiceSyncs s LEFT JOIN dbo.Users u ON u.Id=s.ActorId WHERE s.CustomerId=@customer ORDER BY s.StartedAt DESC;
""";

    // Customers with an EINVOICE_PORTAL account or any downloaded invoice.
    public const string Overview = """
SELECT c.Id,c.Code,c.Name,c.TaxCode,
 CAST(CASE WHEN EXISTS(SELECT 1 FROM dbo.CustomerSystemAccounts a WHERE a.CustomerId=c.Id AND a.SystemType='EINVOICE_PORTAL' AND a.IsDeleted=0) THEN 1 ELSE 0 END AS bit),
 ISNULL(x.Sold,0),ISNULL(x.Purchase,0),ISNULL(x.Problems,0),ISNULL(x.MissingXml,0),ls.StartedAt,ls.Status
FROM dbo.Customers c
OUTER APPLY (SELECT SUM(CASE WHEN i.Direction='SOLD' THEN 1 ELSE 0 END) Sold,SUM(CASE WHEN i.Direction='PURCHASE' THEN 1 ELSE 0 END) Purchase,
  SUM(CASE WHEN (i.Status IN (4,5,6) OR i.ProcessStatus IN (2,4)) THEN 1 ELSE 0 END) Problems,SUM(CASE WHEN i.XmlContent IS NULL THEN 1 ELSE 0 END) MissingXml
  FROM dbo.CustomerTaxInvoices i WHERE i.CustomerId=c.Id) x
OUTER APPLY (SELECT TOP 1 s.StartedAt,s.Status FROM dbo.CustomerTaxInvoiceSyncs s WHERE s.CustomerId=c.Id ORDER BY s.StartedAt DESC) ls
WHERE c.IsDeleted=0 AND (EXISTS(SELECT 1 FROM dbo.CustomerSystemAccounts a WHERE a.CustomerId=c.Id AND a.SystemType='EINVOICE_PORTAL' AND a.IsDeleted=0)
  OR EXISTS(SELECT 1 FROM dbo.CustomerTaxInvoices i WHERE i.CustomerId=c.Id))
ORDER BY c.Name;
""";
}

public sealed class SqlTaxInvoiceStore(IConfiguration configuration) : ITaxInvoiceStore
{
    private SqlConnection Connection() => new(configuration["Database:ConnectionString"]);

    public async Task<TaxPortalAccount?> GetPortalAccountAsync(Guid customerId)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = Command(cn, null, TaxInvoiceSql.PortalAccount, ("@customer", customerId));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new(r.GetGuid(0), Text(r, 1), r.GetBoolean(2), r.GetString(3)) : null;
    }

    public async Task<TaxPortalLoginSecret> ReadLoginSecretAsync(Guid customerId, Guid actor, string? ip)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        Guid id; string? username; byte[]? cipher;
        await using (var cmd = Command(cn, tx, TaxInvoiceSql.LoginSecret, ("@customer", customerId)))
        await using (var r = await cmd.ExecuteReaderAsync())
        {
            if (!await r.ReadAsync()) return new(TaxPortalLoginOutcome.NoAccount, Guid.Empty, null, null);
            id = r.GetGuid(0); username = Text(r, 1); cipher = r.IsDBNull(2) ? null : (byte[])r[2];
        }
        if (cipher is null || string.IsNullOrWhiteSpace(username)) return new(TaxPortalLoginOutcome.NoPassword, id, username, null);
        try
        {
            // Always durable: the customer's password is never used without a trace.
            await AuditSql.WriteOrThrowAsync(cn, tx, requireDurable: true, actor, "TAX_INVOICE_PORTAL_LOGIN", "dbo.CustomerSystemAccounts", id.ToString(), "{}",
                AuditSql.Json(("customerId", customerId), ("systemType", "EINVOICE_PORTAL")), ip);
            await tx.CommitAsync();
            return new(TaxPortalLoginOutcome.Ready, id, username, cipher);
        }
        catch (AuditUnavailableException)
        {
            return new(TaxPortalLoginOutcome.AuditUnavailable, id, username, null);
        }
    }

    public async Task<TaxInvoiceUpsertResult> UpsertAsync(Guid customerId, IReadOnlyList<TaxInvoiceRecord> invoices)
    {
        int inserted = 0, updated = 0;
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        foreach (var i in invoices)
        {
            await using var update = Command(cn, tx, TaxInvoiceSql.Update, ("@customer", customerId));
            AddInvoice(update, i);
            if (await update.ExecuteNonQueryAsync() == 1) { updated++; continue; }
            await using var insert = Command(cn, tx, TaxInvoiceSql.Insert, ("@customer", customerId));
            AddInvoice(insert, i);
            if (await insert.ExecuteNonQueryAsync() == 1) inserted++; else updated++;
        }
        await tx.CommitAsync();
        return new(inserted, updated);
    }

    public Task<IReadOnlyList<TaxInvoiceRow>> ListAsync(Guid customerId, TaxInvoiceFilter filter, int max) =>
        Rows(TaxInvoiceSql.List, ("@customer", customerId), ("@from", filter.From.ToDateTime(TimeOnly.MinValue)), ("@to", filter.To.ToDateTime(TimeOnly.MinValue)),
            ("@direction", filter.Direction), ("@problems", filter.ProblemsOnly), ("@max", max));

    public Task<IReadOnlyList<TaxInvoiceRow>> MissingXmlAsync(Guid customerId, DateOnly from, DateOnly to, int max) =>
        Rows(TaxInvoiceSql.MissingXml, ("@customer", customerId), ("@from", from.ToDateTime(TimeOnly.MinValue)), ("@to", to.ToDateTime(TimeOnly.MinValue)), ("@max", max));

    public async Task SaveXmlAsync(Guid customerId, Guid invoiceId, GdtXmlFile file)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = Command(cn, null, TaxInvoiceSql.SaveXml, ("@id", invoiceId), ("@customer", customerId), ("@name", file.FileName));
        cmd.Parameters.Add("@xml", SqlDbType.VarBinary, -1).Value = file.Content;
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task SaveXmlErrorAsync(Guid customerId, Guid invoiceId, string error)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = Command(cn, null, TaxInvoiceSql.SaveXmlError, ("@id", invoiceId), ("@customer", customerId), ("@error", error.Length > 400 ? error[..400] : error));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<GdtXmlFile?> GetXmlAsync(Guid customerId, Guid invoiceId)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = Command(cn, null, TaxInvoiceSql.GetXml, ("@id", invoiceId), ("@customer", customerId));
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new(Text(r, 0) ?? "hoadon.xml", (byte[])r[1]) : null;
    }

    public async Task<IReadOnlyList<(TaxInvoiceRow Row, byte[] Xml)>> XmlFilesAsync(Guid customerId, string? direction, DateOnly from, DateOnly to, int max)
    {
        var list = new List<(TaxInvoiceRow, byte[])>();
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = Command(cn, null, TaxInvoiceSql.XmlFiles, ("@customer", customerId), ("@direction", direction),
            ("@from", from.ToDateTime(TimeOnly.MinValue)), ("@to", to.ToDateTime(TimeOnly.MinValue)), ("@max", max));
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add((Row(r), (byte[])r[20]));
        return list;
    }

    public async Task<Guid> StartSyncAsync(Guid customerId, DateOnly from, DateOnly to, string directions, Guid actor)
    {
        var id = Guid.NewGuid();
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = Command(cn, null, TaxInvoiceSql.StartSync, ("@id", id), ("@customer", customerId), ("@from", from.ToDateTime(TimeOnly.MinValue)),
            ("@to", to.ToDateTime(TimeOnly.MinValue)), ("@directions", directions), ("@actor", actor));
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    public async Task FinishSyncAsync(Guid syncId, string status, int received, int inserted, int xml, string? message)
    {
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = Command(cn, null, TaxInvoiceSql.FinishSync, ("@id", syncId), ("@status", status), ("@received", received), ("@inserted", inserted), ("@xml", xml),
            ("@message", message is { Length: > 1000 } ? message[..1000] : message));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<IReadOnlyList<TaxInvoiceSyncRow>> RecentSyncsAsync(Guid customerId, int max)
    {
        var list = new List<TaxInvoiceSyncRow>();
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = Command(cn, null, TaxInvoiceSql.RecentSyncs, ("@customer", customerId), ("@max", max));
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(new(r.GetGuid(0), DateOnly.FromDateTime(r.GetDateTime(1)), DateOnly.FromDateTime(r.GetDateTime(2)), r.GetString(3), r.GetDateTime(4),
                r.IsDBNull(5) ? null : r.GetDateTime(5), r.GetString(6), r.GetInt32(7), r.GetInt32(8), r.GetInt32(9), Text(r, 10), Text(r, 11)));
        return list;
    }

    public async Task<IReadOnlyList<TaxInvoiceCustomerSummary>> OverviewAsync()
    {
        var list = new List<TaxInvoiceCustomerSummary>();
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = Command(cn, null, TaxInvoiceSql.Overview);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(new(r.GetGuid(0), r.GetString(1), r.GetString(2), Text(r, 3), r.GetBoolean(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8),
                r.IsDBNull(9) ? null : r.GetDateTime(9), Text(r, 10)));
        return list;
    }

    private async Task<IReadOnlyList<TaxInvoiceRow>> Rows(string sql, params (string Name, object? Value)[] parameters)
    {
        var list = new List<TaxInvoiceRow>();
        await using var cn = Connection();
        await cn.OpenAsync();
        await using var cmd = Command(cn, null, sql, parameters);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(Row(r));
        return list;
    }

    private static TaxInvoiceRow Row(SqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), Text(r, 3), Text(r, 4), Text(r, 5), r.GetString(6), r.GetString(7),
        r.GetString(8), DateOnly.FromDateTime(r.GetDateTime(9)), Dec(r, 10), Dec(r, 11), Dec(r, 12), Text(r, 13), Int(r, 14), Int(r, 15), r.GetBoolean(16), Text(r, 17), r.GetDateTime(18), r.GetString(19));

    private static void AddInvoice(SqlCommand cmd, TaxInvoiceRecord i)
    {
        Add(cmd, "@Direction", i.Direction); Add(cmd, "@SellerTaxCode", i.SellerTaxCode); Add(cmd, "@SellerName", i.SellerName); Add(cmd, "@BuyerTaxCode", i.BuyerTaxCode);
        Add(cmd, "@BuyerName", i.BuyerName); Add(cmd, "@TemplateCode", i.TemplateCode); Add(cmd, "@Series", i.Series); Add(cmd, "@Number", i.Number);
        cmd.Parameters.Add("@InvoiceDate", SqlDbType.Date).Value = i.InvoiceDate.ToDateTime(TimeOnly.MinValue);
        AddDec(cmd, "@AmountBeforeTax", i.AmountBeforeTax); AddDec(cmd, "@TaxAmount", i.TaxAmount); AddDec(cmd, "@TotalAmount", i.TotalAmount);
        Add(cmd, "@Currency", i.Currency); Add(cmd, "@Status", i.Status); Add(cmd, "@ProcessStatus", i.ProcessStatus);
        cmd.Parameters.Add("@RawJson", SqlDbType.NVarChar, -1).Value = i.RawJson;
        Add(cmd, "@Source", i.Source);
    }

    private static void AddDec(SqlCommand cmd, string name, decimal? value)
    {
        var p = cmd.Parameters.Add(name, SqlDbType.Decimal);
        p.Precision = 19; p.Scale = 4;
        p.Value = (object?)value ?? DBNull.Value;
    }

    private static void Add(SqlCommand cmd, string name, object? value) => cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);

    private static SqlCommand Command(SqlConnection cn, SqlTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
    {
        var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private static string? Text(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static decimal? Dec(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDecimal(i);
    private static int? Int(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt32(i);
}
