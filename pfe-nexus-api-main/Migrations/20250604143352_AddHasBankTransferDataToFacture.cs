using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PfeNexusApi.Migrations
{
    /// <inheritdoc />
    public partial class AddHasBankTransferDataToFacture : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasBankTransferData",
                table: "Factures",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HasBankTransferData",
                table: "Factures");
        }
    }
}
