using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using QuickBite.Order.Domain.Enums;
using QuickBite.Order.Domain.Orders.Billing;
using QuickBite.Order.Domain.Orders.Entities;
using QuickBite.Order.Domain.Orders.ValueObjects;
using QuickBite.Order.Infrastructure.Billing;
using Shouldly;
using Volo.Abp;
using Xunit;
using AggregateRoots = QuickBite.Order.Domain.Orders.AggregateRoots.Order;

namespace QuickBite.Order.Domain.Tests.Orders;

public class OrderBillingInfrastructureTests
{
    private static AggregateRoots CreateSampleCompletedOrder()
    {
        var address = new DeliveryAddress(
            "Nguyễn Văn An",
            "0901234567",
            "123 Lê Lợi",
            "Bến Nghé",
            "Quận 1",
            "TP. Hồ Chí Minh",
            "Giao tận tay");

        var order = new AggregateRoots(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            address,
            Guid.NewGuid(),
            PaymentMethod.Wallet);

        order.SetOrderCode("QB-2026-000999");
        order.SetPaymentTransactionId("WALLET-TX-20261217");
        order.AddItem(new OrderItem(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Phở Bò Đặc Biệt",
            2,
            75000m,
            "Tô lớn",
            "[\"Thêm trứng chần\",\"Quẩy giòn\"]"));

        order.Submit();
        order.UpdateStatus(OrderStatus.WaitingPayment);
        order.Confirm();
        order.UpdateStatus(OrderStatus.Preparing);
        order.UpdateStatus(OrderStatus.Delivering);
        order.UpdateStatus(OrderStatus.Completed);

        return order;
    }

    private static QuickSignHttpClient CreateClient(HttpMessageHandler handler, QuickSignOptions? options = null)
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost:5001/")
        };

        var effectiveOptions = options ?? new QuickSignOptions
        {
            BaseUrl = "http://localhost:5001",
            ApiKey = "qs_live_test_key_1234567890",
            DownloadRetryCount = 2,
            MaxRetryAfterSeconds = 0
        };

        return new QuickSignHttpClient(
            httpClient,
            Options.Create(effectiveOptions),
            NullLogger<QuickSignHttpClient>.Instance);
    }

    [Fact]
    public void QuestPdfOrderBillGenerator_Should_Generate_Valid_Pdf_With_Vietnamese_Content()
    {
        var generator = new QuestPdfOrderBillGenerator();
        var order = CreateSampleCompletedOrder();

        var pdfBytes = generator.GeneratePdf(order);

        pdfBytes.ShouldNotBeNull();
        pdfBytes.Length.ShouldBeGreaterThan(1000);
        Encoding.ASCII.GetString(pdfBytes, 0, 5).ShouldBe("%PDF-");
    }

    [Fact]
    public async Task SignPdfAsync_Should_Send_ApiKey_Multipart_And_Return_DocumentId_And_Code()
    {
        string? capturedApiKey = null;
        string? capturedBody = null;
        string? capturedPath = null;
        var expectedSignedBytes = Encoding.ASCII.GetBytes("%PDF-1.7 signed-content");

        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedPath = req.RequestUri?.PathAndQuery;
            capturedApiKey = req.Headers.TryGetValues("X-API-Key", out var keys) ? string.Join(",", keys) : null;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);

            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(expectedSignedBytes)
            };
            resp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            resp.Headers.Add("X-Document-Id", "3fa85f64-5717-4562-b3fc-2c963f66afa6");
            resp.Headers.Add("X-Document-Code", "DOC-2026-AB12CD34");
            return resp;
        });

        var client = CreateClient(handler);
        var result = await client.SignPdfAsync(new QuickSignPdfRequest(
            Encoding.ASCII.GetBytes("%PDF-1.4 raw"),
            "QuickBite_Bill_QB-2026-000999.pdf"));

        capturedPath.ShouldBe("/api/v1/sign/pdf");
        capturedApiKey.ShouldBe("qs_live_test_key_1234567890");
        capturedBody.ShouldNotBeNull();
        capturedBody.ShouldContain("name=file");
        capturedBody.ShouldContain("name=reason");
        capturedBody.ShouldContain("name=location");
        capturedBody.ShouldContain("name=appearance");

        result.DocumentId.ShouldBe("3fa85f64-5717-4562-b3fc-2c963f66afa6");
        result.DocumentCode.ShouldBe("DOC-2026-AB12CD34");
        result.SignedPdfBytes.ShouldBe(expectedSignedBytes);
    }

    [Fact]
    public async Task DownloadDocumentByIdAsync_Should_Retry_On_503_And_Return_Pdf()
    {
        int attemptCount = 0;
        var expectedPdf = Encoding.ASCII.GetBytes("%PDF-1.7 downloaded");

        var handler = new StubHttpMessageHandler((req, ct) =>
        {
            attemptCount++;
            if (attemptCount == 1)
            {
                var retryResp = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent("{\"errorCode\":\"SERVICE_UNAVAILABLE\",\"httpStatus\":503}")
                };
                retryResp.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
                return Task.FromResult(retryResp);
            }

            var okResp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(expectedPdf)
            };
            okResp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            okResp.Headers.Add("X-Document-Id", "3fa85f64-5717-4562-b3fc-2c963f66afa6");
            okResp.Headers.Add("X-Document-Code", "DOC-2026-AB12CD34");
            return Task.FromResult(okResp);
        });

        var client = CreateClient(handler);
        var downloaded = await client.DownloadDocumentByIdAsync("3fa85f64-5717-4562-b3fc-2c963f66afa6");

        attemptCount.ShouldBe(2);
        downloaded.DocumentId.ShouldBe("3fa85f64-5717-4562-b3fc-2c963f66afa6");
        downloaded.DocumentCode.ShouldBe("DOC-2026-AB12CD34");
        downloaded.ContentBytes.ShouldBe(expectedPdf);
    }

    [Fact]
    public async Task DownloadDocumentByCodeAsync_Should_Normalize_Code_And_Call_Code_Endpoint()
    {
        string? capturedPath = null;
        var expectedPdf = Encoding.ASCII.GetBytes("%PDF-1.7 by-code");

        var handler = new StubHttpMessageHandler((req, ct) =>
        {
            capturedPath = req.RequestUri?.PathAndQuery;
            var okResp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(expectedPdf)
            };
            okResp.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            okResp.Headers.Add("X-Document-Id", "3fa85f64-5717-4562-b3fc-2c963f66afa6");
            okResp.Headers.Add("X-Document-Code", "DOC-2026-AB12CD34");
            return Task.FromResult(okResp);
        });

        var client = CreateClient(handler);
        var downloaded = await client.DownloadDocumentByCodeAsync("doc-2026-ab12cd34");

        capturedPath.ShouldBe("/api/v1/documents/code/DOC-2026-AB12CD34/download");
        downloaded.ContentBytes.ShouldBe(expectedPdf);
    }

    [Fact]
    public async Task DownloadDocumentByIdAsync_Should_Throw_BillNotIssued_On_404()
    {
        var handler = new StubHttpMessageHandler((req, ct) =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("{\"errorCode\":\"DOCUMENT_NOT_FOUND\",\"httpStatus\":404}")
            };
            return Task.FromResult(resp);
        });

        var client = CreateClient(handler);
        var ex = await Should.ThrowAsync<BusinessException>(() =>
            client.DownloadDocumentByIdAsync("3fa85f64-5717-4562-b3fc-2c963f66afa6"));

        ex.Code.ShouldBe(OrderDomainErrorCodes.BillNotIssued);
    }

    [Fact]
    public async Task SignPdfAsync_Should_Throw_QuickSignServiceUnavailable_On_422()
    {
        var handler = new StubHttpMessageHandler((req, ct) =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
            {
                Content = new StringContent("{\"errorCode\":\"CERT_REVOKED_AT_SIGNING\",\"httpStatus\":422,\"traceId\":\"trace-1\"}")
            };
            return Task.FromResult(resp);
        });

        var client = CreateClient(handler);
        var ex = await Should.ThrowAsync<BusinessException>(() =>
            client.SignPdfAsync(new QuickSignPdfRequest(Encoding.ASCII.GetBytes("%PDF-1.4"), "bill.pdf")));

        ex.Code.ShouldBe(OrderDomainErrorCodes.QuickSignServiceUnavailable);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return _handler(request, cancellationToken);
        }
    }
}
