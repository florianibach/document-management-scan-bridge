using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PaperlessScanBridge.Infrastructure.Persistence.Migrations;

[DbContext(typeof(BridgeDbContext))]
[Migration("20261228000000_AddBackgroundNotifications")]
public sealed class AddBackgroundNotifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("PushSubscriptions", table => new
        {
            Id = table.Column<string>("TEXT", nullable: false),
            ProfileId = table.Column<string>("TEXT", nullable: false),
            Endpoint = table.Column<string>("TEXT", nullable: false),
            P256dh = table.Column<string>("TEXT", nullable: false),
            AuthSecret = table.Column<string>("TEXT", nullable: false),
            Label = table.Column<string>("TEXT", nullable: false),
            CreatedAt = table.Column<DateTimeOffset>("TEXT", nullable: false),
            LastSuccessAt = table.Column<DateTimeOffset>("TEXT", nullable: true),
            LastFailureAt = table.Column<DateTimeOffset>("TEXT", nullable: true),
            FailureCount = table.Column<int>("INTEGER", nullable: false),
            LastFailureStatusCode = table.Column<int>("INTEGER", nullable: true)
        }, constraints: table => table.PrimaryKey("PK_PushSubscriptions", column => column.Id));
        migrationBuilder.CreateIndex("IX_PushSubscriptions_Endpoint", "PushSubscriptions", "Endpoint", unique: true);
        migrationBuilder.CreateIndex("IX_PushSubscriptions_ProfileId", "PushSubscriptions", "ProfileId");

        migrationBuilder.CreateTable("BackgroundNotificationDeliveries", table => new
        {
            Id = table.Column<long>("INTEGER", nullable: false)
                .Annotation("Sqlite:Autoincrement", true),
            ProfileId = table.Column<string>("TEXT", nullable: false),
            SessionId = table.Column<Guid>("TEXT", nullable: false),
            EventKey = table.Column<string>("TEXT", nullable: false),
            CreatedAt = table.Column<DateTimeOffset>("TEXT", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_BackgroundNotificationDeliveries", column => column.Id));
        migrationBuilder.CreateIndex("IX_BackgroundNotificationDeliveries_ProfileId_SessionId_EventKey",
            "BackgroundNotificationDeliveries", ["ProfileId", "SessionId", "EventKey"], unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("BackgroundNotificationDeliveries");
        migrationBuilder.DropTable("PushSubscriptions");
    }
}
