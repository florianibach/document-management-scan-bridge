using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PaperlessScanBridge.Infrastructure.Persistence.Migrations;

[DbContext(typeof(BridgeDbContext))]
[Migration("20261226000000_AddResumableScanSessions")]
public sealed class AddResumableScanSessions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("SnapshotJson", "ScanSessionOwners", type: "TEXT", nullable: true);
        migrationBuilder.CreateIndex("IX_ScanSessionOwners_ProfileId", "ScanSessionOwners", "ProfileId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_ScanSessionOwners_ProfileId", "ScanSessionOwners");
        migrationBuilder.DropColumn("SnapshotJson", "ScanSessionOwners");
    }
}
