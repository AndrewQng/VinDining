using System.Net;
using API.DTOs;
using API.Models.Enums;

namespace UnitTests.Rbac;

public class RbacInvoiceAndBillingIntegrationTests
{
    [Fact]
    public async Task InvoiceAndCheckoutEndpoints_WithoutToken_Return401()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var dummyInvoiceId = Guid.NewGuid();
        var dummyOrderId = Guid.NewGuid();

        var endpoints = new (HttpMethod Method, string Url, object? Body)[]
        {
            (HttpMethod.Post, $"/api/tables/{data.TableB03.Id}/request-checkout", null),
            (HttpMethod.Get, $"/api/invoices/preview/{data.TableB03.Id}", null),
            (HttpMethod.Post, $"/api/invoices/{data.TableB03.Id}/print-preview", null),
            (HttpMethod.Post, "/api/invoices/settle", new SettleInvoiceDto(dummyOrderId, PaymentMethod.Cash)),
            (HttpMethod.Post, $"/api/invoices/{data.TableB03.Id}/settle", new SettleInvoiceDto(dummyOrderId, PaymentMethod.Card)),
            (HttpMethod.Get, "/api/invoices", null),
            (HttpMethod.Get, $"/api/invoices/{dummyInvoiceId}", null)
        };

        foreach (var (method, url, body) in endpoints)
        {
            var res = await RbacWebApplicationFactory.SendAsync(client, method, url, jsonBody: body);
            await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(res, HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task RequestCheckout_EnforcesInvoiceRequestPermissionAndVerifiesJson()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var (order, _) = await factory.SeedOccupiedTableWithServedOrderAsync(
            data.TableB03.Id,
            data.Waitstaff.Id,
            data.AppetizerItem,
            quantity: 2);

        // invoice.request: Expediter & Cashier -> 403; Waitstaff -> 200
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(
                client, HttpMethod.Post, $"/api/tables/{data.TableB03.Id}/request-checkout", data.ExpediterToken),
            HttpStatusCode.Forbidden);

        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(
                client, HttpMethod.Post, $"/api/tables/{data.TableB03.Id}/request-checkout", data.CashierToken),
            HttpStatusCode.Forbidden);

        var waitCheckout = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, $"/api/tables/{data.TableB03.Id}/request-checkout", data.WaitstaffToken);
        Assert.Equal(HttpStatusCode.OK, waitCheckout.StatusCode);
        var json = await RbacWebApplicationFactory.ReadJsonAsync(waitCheckout);
        Assert.True(json.GetProperty("success").GetBoolean());
        Assert.Equal(data.TableB03.Id, json.GetProperty("id").GetGuid());
        Assert.Equal("PaymentPending", json.GetProperty("status").GetString());
        Assert.Equal(order.Id, json.GetProperty("currentOrderId").GetGuid());
    }

    [Fact]
    public async Task InvoiceReadPrintAndSettle_EnforceCashierAndAdminPermissionsAndVerifyAmounts()
    {
        await using var factory = new RbacWebApplicationFactory();
        var data = await factory.SeedAsync();
        using var client = factory.CreateClient();

        var resv = await factory.SeedReservationAsync(
            data.TableV01.Id,
            "BOOK-INV-01",
            "Trương Mỹ Linh",
            "0905551122",
            ReservationStatus.Completed,
            DateTime.UtcNow.AddMinutes(-30),
            partySize: 2,
            depositStatus: DepositStatus.Paid,
            depositAmount: 500_000m);

        // Order 1 on V01: 2 x 350,000 = 700,000; SC 5% = 35,000; VAT 10% on 735,000 = 73,500; Gross = 808,500; Deposit = 500,000 -> Final = 308,500
        var (order1, _) = await factory.SeedOccupiedTableWithServedOrderAsync(
            data.TableV01.Id,
            data.Waitstaff.Id,
            data.AppetizerItem,
            quantity: 2,
            reservationId: resv.Id);

        // Order 2 on B04 for Admin settle test
        var (order2, _) = await factory.SeedOccupiedTableWithServedOrderAsync(
            data.TableB04.Id,
            data.Waitstaff.Id,
            data.MainCourseItem,
            quantity: 1);

        // invoice.read (preview): Waitstaff & Expediter -> 403; Cashier -> 200
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, $"/api/invoices/preview/{data.TableV01.Id}", data.WaitstaffToken),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, $"/api/invoices/preview/{data.TableV01.Id}", data.ExpediterToken),
            HttpStatusCode.Forbidden);

        var previewRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Get, $"/api/invoices/preview/{data.TableV01.Id}", data.CashierToken);
        Assert.Equal(HttpStatusCode.OK, previewRes.StatusCode);
        var previewJson = await RbacWebApplicationFactory.ReadJsonAsync(previewRes);
        Assert.Equal(order1.Id, previewJson.GetProperty("orderId").GetGuid());
        Assert.Equal(700_000m, previewJson.GetProperty("subtotal").GetDecimal());
        Assert.Equal(35_000m, previewJson.GetProperty("serviceCharge").GetDecimal());
        Assert.Equal(73_500m, previewJson.GetProperty("vatAmount").GetDecimal());
        Assert.Equal(500_000m, previewJson.GetProperty("deductedDeposit").GetDecimal());
        Assert.Equal(308_500m, previewJson.GetProperty("finalAmount").GetDecimal());

        // invoice.print: Waitstaff & Expediter -> 403; Cashier -> 200
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, $"/api/invoices/{data.TableV01.Id}/print-preview", data.WaitstaffToken),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, $"/api/invoices/{data.TableV01.Id}/print-preview", data.ExpediterToken),
            HttpStatusCode.Forbidden);

        var printRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, $"/api/invoices/{data.TableV01.Id}/print-preview", data.CashierToken);
        Assert.Equal(HttpStatusCode.OK, printRes.StatusCode);
        var printJson = await RbacWebApplicationFactory.ReadJsonAsync(printRes);
        Assert.True(printJson.GetProperty("success").GetBoolean());
        Assert.Equal(308_500m, printJson.GetProperty("preBill").GetProperty("finalAmount").GetDecimal());

        // invoice.settle: Waitstaff & Expediter -> 403; Cashier -> 200; Admin -> 200
        var settleDto1 = new SettleInvoiceDto(order1.Id, PaymentMethod.BankTransfer);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/invoices/settle", data.WaitstaffToken, settleDto1),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Post, "/api/invoices/settle", data.ExpediterToken, settleDto1),
            HttpStatusCode.Forbidden);

        var cashierSettleRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, "/api/invoices/settle", data.CashierToken, settleDto1);
        Assert.Equal(HttpStatusCode.OK, cashierSettleRes.StatusCode);
        var settledJson = await RbacWebApplicationFactory.ReadJsonAsync(cashierSettleRes);
        var invoiceId1 = settledJson.GetProperty("invoiceId").GetGuid();
        Assert.True(settledJson.GetProperty("success").GetBoolean());
        Assert.Equal(order1.Id, settledJson.GetProperty("orderId").GetGuid());
        Assert.Equal(308_500m, settledJson.GetProperty("finalTotal").GetDecimal());
        Assert.Equal("BankTransfer", settledJson.GetProperty("paymentMethod").GetString());
        Assert.True(settledJson.GetProperty("isPaid").GetBoolean());
        Assert.StartsWith("survey-", settledJson.GetProperty("surveyToken").GetString());

        var adminSettleRes = await RbacWebApplicationFactory.SendAsync(
            client, HttpMethod.Post, $"/api/invoices/{data.TableB04.Id}/settle", data.AdminToken,
            new SettleInvoiceDto(order2.Id, PaymentMethod.Card));
        Assert.Equal(HttpStatusCode.OK, adminSettleRes.StatusCode);

        // invoice.read (list & by id): Waitstaff & Expediter -> 403; Cashier & Admin -> 200
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/invoices", data.WaitstaffToken),
            HttpStatusCode.Forbidden);
        await RbacWebApplicationFactory.AssertErrorEnvelopeAsync(
            await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, $"/api/invoices/{invoiceId1}", data.ExpediterToken),
            HttpStatusCode.Forbidden);

        var listRes = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, "/api/invoices", data.CashierToken);
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        var listJson = await RbacWebApplicationFactory.ReadJsonAsync(listRes);
        Assert.True(listJson.GetArrayLength() >= 2);

        var detailRes = await RbacWebApplicationFactory.SendAsync(client, HttpMethod.Get, $"/api/invoices/{invoiceId1}", data.AdminToken);
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        var detailJson = await RbacWebApplicationFactory.ReadJsonAsync(detailRes);
        Assert.Equal(invoiceId1, detailJson.GetProperty("id").GetGuid());
        Assert.Equal(308_500m, detailJson.GetProperty("finalTotal").GetDecimal());
        Assert.True(detailJson.GetProperty("isPaid").GetBoolean());
    }
}
