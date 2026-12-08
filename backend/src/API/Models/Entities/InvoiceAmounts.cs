namespace API.Models.Entities;

public readonly record struct InvoiceAmounts(decimal Subtotal, decimal ServiceCharge, decimal VatAmount, decimal DeductedDeposit)
{
    public decimal TotalAmount => Math.Max(0m, Subtotal + ServiceCharge + VatAmount - DeductedDeposit);

    public static InvoiceAmounts Calculate(decimal subtotal, decimal paidDeposit)
    {
        var serviceCharge = Math.Round(subtotal * 0.05m, 0, MidpointRounding.AwayFromZero);
        var vatAmount = Math.Round((subtotal + serviceCharge) * 0.10m, 0, MidpointRounding.AwayFromZero);
        return new InvoiceAmounts(subtotal, serviceCharge, vatAmount, paidDeposit);
    }
}
