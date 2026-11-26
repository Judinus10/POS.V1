using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Xpos.Infrastructure.Migrations;

[DbContext(typeof(PosDatabase))]
[Migration("20261126000100_InitialStore")]
public sealed class InitialStore : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.CreateTable("pos_sections", table => new
        {
            Name = table.Column<string>(type: "TEXT", nullable: false),
            Payload = table.Column<string>(type: "TEXT", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_pos_sections", x => x.Name));
        migration.CreateTable("store_state", table => new
        {
            Id = table.Column<int>(type: "INTEGER", nullable: false),
            Revision = table.Column<long>(type: "INTEGER", nullable: false),
            Imported = table.Column<bool>(type: "INTEGER", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_store_state", x => x.Id));
        migration.Sql("INSERT INTO store_state (Id, Revision, Imported) VALUES (1, 0, 0)");
    }
    protected override void Down(MigrationBuilder migration)
    {
        migration.DropTable("pos_sections"); migration.DropTable("store_state");
    }
    protected override void BuildTargetModel(ModelBuilder model)
    {
        model.HasAnnotation("ProductVersion", "10.0.0");
        PosDatabase.Configure(model);
    }
}

[DbContext(typeof(PosDatabase))]
internal sealed class PosDatabaseSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder model)
    {
        model.HasAnnotation("ProductVersion", "10.0.0");
        PosDatabase.Configure(model);
    }
}
