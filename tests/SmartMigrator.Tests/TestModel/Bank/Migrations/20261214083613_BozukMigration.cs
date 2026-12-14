using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartMigrator.Tests.TestModel.Bank.Migrations
{
    /// <inheritdoc />
    public partial class BozukMigration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1) Transaction DIŞINDA çalışır ve kalıcı olur: veriyi bozar.
            migrationBuilder.Sql("UPDATE [Accounts] SET [Balance] = 0;", suppressTransaction: true);

            // 2) Bilerek hata: migration yarıda kalır, bozulmuş veri geride kalır.
            migrationBuilder.Sql("THROW 50000, N'Bilerek hata veren migration', 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
