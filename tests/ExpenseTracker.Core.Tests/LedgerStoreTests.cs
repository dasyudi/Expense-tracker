using ExpenseTracker.Core;
using Microsoft.Data.Sqlite;

namespace ExpenseTracker.Core.Tests;

[TestClass]
public sealed class LedgerStoreTests
{
    private string directory = null!;
    private LedgerStore store = null!;

    [TestInitialize]
    public void Setup()
    {
        directory = Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"));
        store = new LedgerStore(Path.Combine(directory, "ledger.db"));
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(directory, true);

    [TestMethod]
    [DataRow("1", 1L)]
    [DataRow("1990", 1990L)]
    [DataRow("999999999", 999999999L)]
    public void MoneyUsesWholeYen(string input, long expected) => Assert.AreEqual(expected, Money.ParseYen(input));

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    [DataRow("1.001")]
    [DataRow("100.00")]
    [DataRow("1000000000")]
    [DataRow("NaN")]
    [DataRow("1,00")]
    [DataRow("1e2")]
    public void MoneyRejectsInvalidAmounts(string input) => Assert.Throws<ArgumentException>(() => Money.ParseYen(input));

    [TestMethod]
    public void SaveUpdateDeletePersistAcrossConnections()
    {
        var id = store.Save(Entry("2026-12-02", 1001));
        var reloaded = new LedgerStore(store.DatabasePath);
        Assert.AreEqual(1001L, reloaded.Read().Single().AmountYen);
        reloaded.Save(Entry("2026-12-02", 1299) with { Id = id, Note = "修改后的备注" });
        Assert.AreEqual("修改后的备注", store.Read().Single().Note);
        store.Delete(id);
        Assert.IsEmpty(reloaded.Read());
    }

    [TestMethod]
    public void FiltersRespectMonthBoundariesAndLiteralSearch()
    {
        store.Save(Entry("2026-11-30", 100));
        store.Save(Entry("2026-12-01", 200) with { Note = "晚餐 50% 折扣" });
        store.Save(Entry("2026-12-31", 300) with { Category = "交通" });
        store.Save(Entry("2027-01-01", 400));
        var month = new DateOnly(2026, 12, 2);
        Assert.HasCount(2, store.Read(month));
        Assert.HasCount(1, store.Read(month, "餐饮", "50%"));
        Assert.IsEmpty(store.Read(month, search: "' OR 1=1 --"));
        Assert.AreEqual("2026-12-31", store.Read(month)[0].DateText);
    }

    [TestMethod]
    public void BackupRestoreReplacesLedgerAndKeepsSafetyCopy()
    {
        store.Save(Entry("2026-12-02", 100));
        var backup = Path.Combine(directory, "backup.db");
        store.Backup(backup);
        store.Save(Entry("2026-12-03", 200));
        var safety = store.Restore(backup);
        Assert.HasCount(1, store.Read());
        Assert.HasCount(2, new LedgerStore(safety).Read());
        Assert.HasCount(1, new LedgerStore(backup).Read());
    }

    [TestMethod]
    public void InvalidBackupDoesNotChangeCurrentLedger()
    {
        store.Save(Entry("2026-12-02", 100));
        var badBackup = Path.Combine(directory, "bad.db");
        File.WriteAllText(badBackup, "not a database");
        Assert.Throws<SqliteException>(() => store.Restore(badBackup));
        Assert.AreEqual(100L, store.Read().Single().AmountYen);
    }

    [TestMethod]
    public void ForeignOrNewerDatabaseIsRejectedBeforeReplacement()
    {
        store.Save(Entry("2026-12-02", 100));
        var foreign = Path.Combine(directory, "foreign.db");
        using (var connection = new SqliteConnection($"Data Source={foreign};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version=2; CREATE TABLE other (id INTEGER);";
            command.ExecuteNonQuery();
        }
        Assert.Throws<InvalidDataException>(() => store.Restore(foreign));
        Assert.HasCount(1, store.Read());
    }

    [TestMethod]
    public void CannotUseLiveDatabaseAsBackupOrRestoreTarget()
    {
        store.Save(Entry("2026-12-02", 100));
        Assert.Throws<ArgumentException>(() => store.Backup(store.DatabasePath));
        Assert.Throws<ArgumentException>(() => store.Restore(store.DatabasePath));
        Assert.HasCount(1, store.Read());
    }

    [TestMethod]
    public void ExportEscapesQuotesNewlinesAndSpreadsheetFormulas()
    {
        var path = Path.Combine(directory, "export.csv");
        LedgerStore.ExportCsv([Entry("2026-12-02", 1990) with { Category = "=SUM(1,2)", Note = "备注,\"引号\"\n换行" }], path);
        var bytes = File.ReadAllBytes(path);
        CollectionAssert.AreEqual(new byte[] { 0xef, 0xbb, 0xbf }, bytes[..3]);
        var text = File.ReadAllText(path);
        StringAssert.Contains(text, "\"'=SUM(1,2)\"");
        StringAssert.Contains(text, ",1990,");
        StringAssert.Contains(text, "\"备注,\"\"引号\"\"\n换行\"");
    }

    [TestMethod]
    public void InvalidEntriesCannotBeStored()
    {
        Assert.Throws<ArgumentException>(() => store.Save(Entry("2026-12-02", 0)));
        Assert.Throws<ArgumentException>(() => store.Save(Entry("2026-12-02", 100) with { Category = " " }));
        Assert.Throws<ArgumentException>(() => store.Save(Entry("2026-12-02", 100) with { Kind = (EntryKind)8 }));
        Assert.Throws<ArgumentException>(() => store.Save(Entry("2026-12-02", 100) with { Note = new string('x', 501) }));
        Assert.IsEmpty(store.Read());
    }

    private static LedgerEntry Entry(string date, long cents) => new(0, DateOnly.Parse(date), EntryKind.Expense, "餐饮", cents, "午餐");
}
