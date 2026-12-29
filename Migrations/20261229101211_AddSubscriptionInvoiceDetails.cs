using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CouplesConnect.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionInvoiceDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InvoiceCustomerEmail",
                table: "SubscriptionPayments",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvoiceCustomerName",
                table: "SubscriptionPayments",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvoicePackageName",
                table: "SubscriptionPayments",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InvoicedSessions",
                table: "SubscriptionPayments",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InvoiceCustomerEmail",
                table: "SubscriptionPayments");

            migrationBuilder.DropColumn(
                name: "InvoiceCustomerName",
                table: "SubscriptionPayments");

            migrationBuilder.DropColumn(
                name: "InvoicePackageName",
                table: "SubscriptionPayments");

            migrationBuilder.DropColumn(
                name: "InvoicedSessions",
                table: "SubscriptionPayments");
        }
    }
}
