using Microsoft.Data.Sqlite;
using System.Globalization;
using System.Text;

namespace ExpenseTracker.Core;

public sealed class LedgerStore
{
    public string DatabasePath { get; }

    public LedgerStore(string databasePath)
    {
        DatabasePath = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        using var connection = Open(DatabasePath);
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        var version = Convert.ToInt32(command.ExecuteScalar());
        if (version > 1) throw new InvalidDataException("此账本由较新版本创建，请更新 ExpenseTracker 后打开。");
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS entries (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                date TEXT NOT NULL,
                kind INTEGER NOT NULL CHECK(kind IN (0, 1)),
                category TEXT NOT NULL CHECK(length(category) BETWEEN 1 AND 30),
                amount_yen INTEGER NOT NULL CHECK(amount_yen BETWEEN 1 AND 999999999),
                note TEXT NOT NULL CHECK(length(note) <= 500)
            );
            CREATE INDEX IF NOT EXISTS ix_entries_date ON entries(date);
            PRAGMA user_version = 1;
            """;
        command.ExecuteNonQuery();
    }

    private static SqliteConnection Open(string path, bool readOnly = false)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Pooling = false,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate
        }.ToString());
        connection.Open();
        return connection;
    }

    public IReadOnlyList<LedgerEntry> Read(DateOnly? month = null, string? category = null, string? search = null)
    {
        using var connection = Open(DatabasePath, true);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, date, kind, category, amount_yen, note FROM entries
            WHERE ($month IS NULL OR substr(date, 1, 7) = $month)
              AND ($category IS NULL OR category = $category)
              AND ($search = '' OR instr(lower(note), lower($search)) > 0)
            ORDER BY date DESC, id DESC;
            """;
        command.Parameters.AddWithValue("$month", month is null ? DBNull.Value : month.Value.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$category", (object?)category ?? DBNull.Value);
        command.Parameters.AddWithValue("$search", search?.Trim() ?? "");
        using var reader = command.ExecuteReader();
        var entries = new List<LedgerEntry>();
        while (reader.Read()) entries.Add(new(reader.GetInt64(0), DateOnly.ParseExact(reader.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            (EntryKind)reader.GetInt32(2), reader.GetString(3), reader.GetInt64(4), reader.GetString(5)));
        return entries;
    }

    public long Save(LedgerEntry entry)
    {
        Validate(entry);
        using var connection = Open(DatabasePath);
        using var command = connection.CreateCommand();
        command.CommandText = entry.Id == 0
            ? "INSERT INTO entries(date,kind,category,amount_yen,note) VALUES($date,$kind,$category,$amount,$note) RETURNING id;"
            : "UPDATE entries SET date=$date,kind=$kind,category=$category,amount_yen=$amount,note=$note WHERE id=$id RETURNING id;";
        command.Parameters.AddWithValue("$id", entry.Id);
        command.Parameters.AddWithValue("$date", entry.DateText);
        command.Parameters.AddWithValue("$kind", (int)entry.Kind);
        command.Parameters.AddWithValue("$category", entry.Category.Trim());
        command.Parameters.AddWithValue("$amount", entry.AmountYen);
        command.Parameters.AddWithValue("$note", entry.Note.Trim());
        return Convert.ToInt64(command.ExecuteScalar() ?? throw new InvalidOperationException("这条账单已不存在，请刷新后重试。"));
    }

    private static void Validate(LedgerEntry entry)
    {
        if (entry.Id < 0 || !Enum.IsDefined(entry.Kind) || entry.AmountYen is <= 0 or > Money.MaxYen)
            throw new ArgumentException("账单金额或类型无效。");
        if (string.IsNullOrWhiteSpace(entry.Category) || entry.Category.Trim().Length > 30)
            throw new ArgumentException("分类须为 1 至 30 个字符。");
        if (entry.Note.Length > 500) throw new ArgumentException("备注最多 500 个字符。");
    }

    public void Delete(long id)
    {
        using var connection = Open(DatabasePath);
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM entries WHERE id=$id;";
        command.Parameters.AddWithValue("$id", id);
        if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("这条账单已不存在，请刷新后重试。");
    }

    public void Backup(string destination)
    {
        EnsureDifferentPath(destination);
        // Always build a complete snapshot before replacing an existing backup.
        var temporary = Path.GetFullPath(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var source = Open(DatabasePath, true))
            using (var target = Open(temporary)) source.BackupDatabase(target);
            File.Move(temporary, destination, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public string Restore(string source)
    {
        EnsureDifferentPath(source);
        var staged = DatabasePath + "." + Guid.NewGuid().ToString("N") + ".restore";
        try
        {
            using (var input = Open(source, true))
            using (var output = Open(staged)) input.BackupDatabase(output);
            ValidateBackup(staged);
            var safetyDirectory = Path.Combine(Path.GetDirectoryName(DatabasePath)!, "Backups");
            Directory.CreateDirectory(safetyDirectory);
            var safety = Path.Combine(safetyDirectory, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.db");
            Backup(safety);
            File.Move(staged, DatabasePath, true);
            return safety;
        }
        finally { if (File.Exists(staged)) File.Delete(staged); }
    }

    private void EnsureDifferentPath(string path)
    {
        if (string.Equals(Path.GetFullPath(path), DatabasePath, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请选择账本数据文件以外的备份路径。");
    }

    private static void ValidateBackup(string path)
    {
        using var connection = Open(path, true);
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA quick_check;";
        if (!string.Equals(command.ExecuteScalar()?.ToString(), "ok", StringComparison.Ordinal))
            throw new InvalidDataException("备份文件损坏。");
        command.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(command.ExecuteScalar()) != 1) throw new InvalidDataException("不是受支持的 ExpenseTracker 备份。");
        command.CommandText = "SELECT id,date,kind,category,amount_yen,note FROM entries;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var entry = new LedgerEntry(reader.GetInt64(0), DateOnly.ParseExact(reader.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                (EntryKind)reader.GetInt32(2), reader.GetString(3), reader.GetInt64(4), reader.GetString(5));
            if (entry.Id <= 0) throw new InvalidDataException("备份包含无效的账单编号。");
            Validate(entry);
        }
    }

    public static void ExportCsv(IEnumerable<LedgerEntry> entries, string destination)
    {
        using var writer = new StreamWriter(destination, false, new UTF8Encoding(true));
        writer.WriteLine("日期,类型,分类,金额（日元）,备注");
        foreach (var entry in entries)
            writer.WriteLine(string.Join(",", Quote(entry.DateText), Quote(entry.KindText), Quote(entry.Category),
                (entry.AmountYen).ToString("F0", CultureInfo.InvariantCulture), Quote(entry.Note)));
    }

    private static string Quote(string value)
    {
        if ((value.Length > 0 && "=+-@\t\r\n".Contains(value.TrimStart().FirstOrDefault()))
            || value.StartsWith('\t') || value.StartsWith('\r') || value.StartsWith('\n'))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
