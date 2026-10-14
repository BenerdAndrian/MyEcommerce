using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace backend.Tests.Infrastructure;

// Báo cáo khác biệt giữa model snapshot (migration cuối) và model hiện tại, kèm script SQL Server,
// để duyệt trước khi chạy "dotnet ef migrations add". Không kết nối DB.
// Chỉ chạy khi đặt biến môi trường MIGRATION_DIFF_OUT (thư mục ghi báo cáo).
public class MigrationDiffReport
{
    [Fact]
    public void Write_pending_model_changes_report()
    {
        var outDir = Environment.GetEnvironmentVariable("MIGRATION_DIFF_OUT");
        if (string.IsNullOrWhiteSpace(outDir))
            return;

        var options = new DbContextOptionsBuilder<StoreDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        using var context = new StoreDbContext(options);

        var migrationsAssembly = context.GetService<IMigrationsAssembly>();
        IModel? snapshot = migrationsAssembly.ModelSnapshot?.Model;
        Assert.NotNull(snapshot);

        if (snapshot is IMutableModel mutable)
            snapshot = mutable.FinalizeModel();

        snapshot = context.GetService<IModelRuntimeInitializer>().Initialize(snapshot!, designTime: true);

        var current = context.GetService<IDesignTimeModel>().Model;

        var operations = context.GetService<IMigrationsModelDiffer>()
            .GetDifferences(snapshot.GetRelationalModel(), current.GetRelationalModel());

        Directory.CreateDirectory(outDir);

        var summary = operations.Select(Describe).ToList();
        File.WriteAllLines(Path.Combine(outDir, "operations.txt"), summary);

        var commands = context.GetService<IMigrationsSqlGenerator>().Generate(operations, current);
        File.WriteAllText(
            Path.Combine(outDir, "migration.sql"),
            string.Join("\nGO\n", commands.Select(x => x.CommandText)));

    }

    // Model hiện tại phải khớp snapshot của migration cuối (Baseline, session 6): đổi entity/config mà quên
    // "dotnet ef migrations add" thì test này đỏ. Không kết nối DB.
    [Fact]
    public void Model_has_no_changes_missing_from_migrations()
    {
        var options = new DbContextOptionsBuilder<StoreDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        using var context = new StoreDbContext(options);

        Assert.False(context.Database.HasPendingModelChanges());
    }

    // Script tạo toàn bộ schema + seed (tương đương baseline migration mới, decision "reset").
    // Chỉ chạy khi đặt CREATE_SCRIPT_OUT (đường dẫn file .sql). Không kết nối DB.
    [Fact]
    public void Write_full_create_script()
    {
        var outFile = Environment.GetEnvironmentVariable("CREATE_SCRIPT_OUT");
        if (string.IsNullOrWhiteSpace(outFile))
            return;

        var options = new DbContextOptionsBuilder<StoreDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        using var context = new StoreDbContext(options);

        File.WriteAllText(outFile, context.Database.GenerateCreateScript());
    }

    private static string Describe(MigrationOperation op) => op switch
    {
        CreateTableOperation x => $"CreateTable {x.Name} ({x.Columns.Count} cols, {x.ForeignKeys.Count} FKs: {string.Join(", ", x.ForeignKeys.Select(f => $"{f.PrincipalTable}/{f.OnDelete}"))})",
        DropTableOperation x => $"DropTable {x.Name}  <-- DATA LOSS",
        AddColumnOperation x => $"AddColumn {x.Table}.{x.Name} {x.ClrType.Name} nullable={x.IsNullable} default={x.DefaultValue ?? x.DefaultValueSql ?? "-"}",
        DropColumnOperation x => $"DropColumn {x.Table}.{x.Name}  <-- DATA LOSS",
        AlterColumnOperation x => $"AlterColumn {x.Table}.{x.Name} {x.OldColumn.ClrType.Name}{(x.OldColumn.IsNullable ? "?" : "")} -> {x.ClrType.Name}{(x.IsNullable ? "?" : "")}",
        RenameColumnOperation x => $"RenameColumn {x.Table}.{x.Name} -> {x.NewName}",
        RenameTableOperation x => $"RenameTable {x.Name} -> {x.NewName}",
        AddForeignKeyOperation x => $"AddForeignKey {x.Table}({string.Join(",", x.Columns)}) -> {x.PrincipalTable} {x.OnDelete}",
        DropForeignKeyOperation x => $"DropForeignKey {x.Table}.{x.Name}",
        CreateIndexOperation x => $"CreateIndex {x.Table}({string.Join(",", x.Columns)}) unique={x.IsUnique}",
        DropIndexOperation x => $"DropIndex {x.Table}.{x.Name}",
        AddPrimaryKeyOperation x => $"AddPrimaryKey {x.Table}({string.Join(",", x.Columns)})",
        DropPrimaryKeyOperation x => $"DropPrimaryKey {x.Table}.{x.Name}",
        InsertDataOperation x => $"InsertData {x.Table} ({x.Values.GetLength(0)} rows)",
        UpdateDataOperation x => $"UpdateData {x.Table} ({x.Values.GetLength(0)} rows; cols {string.Join(",", x.Columns)})",
        DeleteDataOperation x => $"DeleteData {x.Table} ({x.KeyValues.GetLength(0)} rows)  <-- DATA LOSS",
        _ => op.GetType().Name
    };
}
