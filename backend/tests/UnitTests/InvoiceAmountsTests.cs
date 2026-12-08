using API.Models.Entities;

namespace UnitTests;

public class InvoiceAmountsTests
{
    [Theory]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(9, 0, 0, 1, 10)]
    [InlineData(10, 0, 1, 1, 12)]
    [InlineData(14, 0, 1, 2, 17)]
    [InlineData(100_000, 50_000, 5_000, 10_500, 65_500)]
    [InlineData(100_000, 115_500, 5_000, 10_500, 0)]
    [InlineData(100_000, 115_501, 5_000, 10_500, 0)]
    public void Calculate_SubtotalAndPaidDeposit_ReturnsRoundedChargesAndBalance(
        int subtotal, int paidDeposit, int expectedFee, int expectedVat, int expectedBalance)
    {
        // Arrange: amounts are expressed in whole VND by each theory row.

        // Act
        var amounts = InvoiceAmounts.Calculate(subtotal, paidDeposit);

        // Assert
        Assert.Equal((decimal)expectedFee, amounts.ServiceCharge);
        Assert.Equal((decimal)expectedVat, amounts.VatAmount);
        Assert.Equal((decimal)expectedBalance, amounts.TotalAmount);
    }
}
