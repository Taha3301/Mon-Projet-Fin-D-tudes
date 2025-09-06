using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PfeNexusApi.Migrations
{
    /// <inheritdoc />
    public partial class AddVatAndShippingToFacture : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ShippingCost",
                table: "Factures",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "VatAmount",
                table: "Factures",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ShippingCost",
                table: "Factures");

            migrationBuilder.DropColumn(
                name: "VatAmount",
                table: "Factures");
        }
    }
}
