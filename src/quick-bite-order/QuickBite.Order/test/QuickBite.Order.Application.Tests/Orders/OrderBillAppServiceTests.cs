using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using NSubstitute;
using QuickBite.Order.Domain.Enums;
using QuickBite.Order.Domain.Orders.Billing;
using QuickBite.Order.Domain.Orders.Entities;
using QuickBite.Order.Domain.Orders.Options;
using QuickBite.Order.Domain.Orders.Repositories;
using QuickBite.Order.Domain.Orders.ValueObjects;
using QuickBite.Order.Orders;
using QuickBite.Order.Permissions;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Users;
using Xunit;
using AggregateRoots = QuickBite.Order.Domain.Orders.AggregateRoots.Order;

namespace QuickBite.Order.Application.Tests.Orders;

public class OrderBillAppServiceTests
{
    private static AggregateRoots CreateCompletedOrder(
        Guid? orderId = null,
        Guid? customerId = null,
        DateTime? completedAt = null)
    {
        var order = new AggregateRoots(
            orderId ?? Guid.NewGuid(),
            customerId ?? Guid.NewGuid(),
            Guid.NewGuid(),
            new DeliveryAddress("Nguyen Van A", "0901234567", "123 Le Loi", "Ben Nghe", "District 1", "Ho Chi Minh", "Note"),
            Guid.NewGuid(),
            PaymentMethod.Wallet);

        order.SetOrderCode("QB-2026-BILL01");
        order.AddItem(new OrderItem(Guid.NewGuid(), Guid.NewGuid(), "Pho Bo", 1, 75000m));
        typeof(AggregateRoots).GetProperty(nameof(AggregateRoots.Status))!.SetValue(order, OrderStatus.Completed);

        if (completedAt.HasValue)
        {
            typeof(AggregateRoots).GetProperty(nameof(AggregateRoots.CompletedAt))!.SetValue(order, completedAt.Value);
        }

        return order;
    }

    private static (
        OrderBillAppService Service,
        IOrderRepository OrderRepository,
        IOrderBillPdfGenerator PdfGenerator,
        IQuickSignClient QuickSignClient,
        ICurrentUser CurrentUser,
        IAuthorizationService AuthorizationService) CreateSut(
            Guid? currentUserId = null,
            string[]? roles = null,
            bool grantAdmin = false,
            bool grantMerchant = false)
    {
        var orderRepository = Substitute.For<IOrderRepository>();
        var pdfGenerator = Substitute.For<IOrderBillPdfGenerator>();
        var quickSignClient = Substitute.For<IQuickSignClient>();
        var currentUser = Substitute.For<ICurrentUser>();
        var authorizationService = Substitute.For<IAbpAuthorizationService>();

        currentUser.Id.Returns(currentUserId);
        currentUser.Roles.Returns(roles ?? Array.Empty<string>());

        authorizationService
            .AuthorizeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<object?>(), OrderPermissions.Orders.AdminView)
            .Returns(grantAdmin ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        authorizationService
            .AuthorizeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<object?>(), OrderPermissions.Orders.Update)
            .Returns(grantMerchant ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var billingOptions = Options.Create(new OrderBillingOptions
        {
            RefundWindowHours = 24d,
            BillDownloadRetentionMonths = 2
        });

        var service = new OrderBillAppService(
            orderRepository,
            pdfGenerator,
            quickSignClient,
            billingOptions,
            currentUser,
            authorizationService);

        return (service, orderRepository, pdfGenerator, quickSignClient, currentUser, authorizationService);
    }

    [Fact]
    public async Task IssueBillAsync_Should_Generate_Sign_And_Persist_For_OrderOwner_After_24Hours()
    {
        var customerId = Guid.NewGuid();
        var order = CreateCompletedOrder(customerId: customerId, completedAt: DateTime.UtcNow.AddHours(-25));
        var (service, orderRepo, pdfGen, qsClient, _, _) = CreateSut(currentUserId: customerId);

        orderRepo.GetAsync(order.Id, includeDetails: true, cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(order));

        var rawPdf = new byte[] { 0x25, 0x50, 0x44, 0x46 };
        pdfGen.GeneratePdf(order).Returns(rawPdf);
        qsClient.SignPdfAsync(Arg.Any<QuickSignPdfRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QuickSignPdfResult(
                "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                "DOC-2026-AB12CD34",
                new byte[] { 1, 2, 3 },
                "QuickBite_Bill_QB-2026-BILL01.pdf")));

        var result = await service.IssueBillAsync(order.Id);

        result.OrderId.ShouldBe(order.Id);
        result.OrderCode.ShouldBe("QB-2026-BILL01");
        result.DocumentId.ShouldBe("3fa85f64-5717-4562-b3fc-2c963f66afa6");
        result.DocumentCode.ShouldBe("DOC-2026-AB12CD34");
        result.IsDownloadable.ShouldBeTrue();

        pdfGen.Received(1).GeneratePdf(order);
        await qsClient.Received(1).SignPdfAsync(Arg.Any<QuickSignPdfRequest>(), Arg.Any<CancellationToken>());
        await orderRepo.Received(1).UpdateAsync(order, autoSave: true, cancellationToken: Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("merchant")]
    public async Task IssueBillAsync_Should_Allow_Admin_And_Merchant_Roles(string role)
    {
        var order = CreateCompletedOrder(customerId: Guid.NewGuid(), completedAt: DateTime.UtcNow.AddHours(-30));
        var (service, orderRepo, pdfGen, qsClient, _, _) = CreateSut(
            currentUserId: Guid.NewGuid(),
            roles: new[] { role });

        orderRepo.GetAsync(order.Id, includeDetails: true, cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(order));
        pdfGen.GeneratePdf(order).Returns(new byte[] { 1, 2, 3 });
        qsClient.SignPdfAsync(Arg.Any<QuickSignPdfRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QuickSignPdfResult("doc-id-1", "DOC-2026-ROLE0001", new byte[] { 4, 5 }, "bill.pdf")));

        var result = await service.IssueBillAsync(order.Id);

        result.DocumentCode.ShouldBe("DOC-2026-ROLE0001");
    }

    [Fact]
    public async Task IssueBillAsync_Should_Throw_BillNotEligibleYet_Before_24Hours()
    {
        var customerId = Guid.NewGuid();
        var order = CreateCompletedOrder(customerId: customerId, completedAt: DateTime.UtcNow.AddHours(-12));
        var (service, orderRepo, pdfGen, qsClient, _, _) = CreateSut(currentUserId: customerId);

        orderRepo.GetAsync(order.Id, includeDetails: true, cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(order));

        var ex = await Should.ThrowAsync<BusinessException>(() => service.IssueBillAsync(order.Id));
        ex.Code.ShouldBe(OrderDomainErrorCodes.BillNotEligibleYet);

        pdfGen.DidNotReceive().GeneratePdf(Arg.Any<AggregateRoots>());
        await qsClient.DidNotReceive().SignPdfAsync(Arg.Any<QuickSignPdfRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IssueBillAsync_Should_Be_Idempotent_When_Bill_Already_Issued()
    {
        var customerId = Guid.NewGuid();
        var order = CreateCompletedOrder(customerId: customerId, completedAt: DateTime.UtcNow.AddDays(-3));
        var issuedAt = DateTime.UtcNow.AddDays(-1);
        order.MarkBillIssued("existing-doc-id", "DOC-2026-EXISTING", issuedAt, issuedAt.AddMonths(2));

        var (service, orderRepo, pdfGen, qsClient, _, _) = CreateSut(currentUserId: customerId);
        orderRepo.GetAsync(order.Id, includeDetails: true, cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(order));

        var result = await service.IssueBillAsync(order.Id);

        result.DocumentId.ShouldBe("existing-doc-id");
        result.DocumentCode.ShouldBe("DOC-2026-EXISTING");
        result.IsDownloadable.ShouldBeTrue();

        pdfGen.DidNotReceive().GeneratePdf(Arg.Any<AggregateRoots>());
        await qsClient.DidNotReceive().SignPdfAsync(Arg.Any<QuickSignPdfRequest>(), Arg.Any<CancellationToken>());
        await orderRepo.DidNotReceive().UpdateAsync(Arg.Any<AggregateRoots>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IssueBillAsync_Should_Serialize_Concurrent_Requests_And_Sign_Once()
    {
        var customerId = Guid.NewGuid();
        var order = CreateCompletedOrder(customerId: customerId, completedAt: DateTime.UtcNow.AddHours(-30));
        var (service, orderRepo, pdfGen, qsClient, _, _) = CreateSut(currentUserId: customerId);

        orderRepo.GetAsync(order.Id, includeDetails: true, cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(order));
        pdfGen.GeneratePdf(order).Returns(new byte[] { 1, 2, 3 });

        qsClient.SignPdfAsync(Arg.Any<QuickSignPdfRequest>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                await Task.Delay(50);
                return new QuickSignPdfResult("doc-id-concurrent", "DOC-2026-CONC0001", new byte[] { 9, 9 }, "bill.pdf");
            });

        var task1 = service.IssueBillAsync(order.Id);
        var task2 = service.IssueBillAsync(order.Id);

        var results = await Task.WhenAll(task1, task2);

        results[0].DocumentCode.ShouldBe("DOC-2026-CONC0001");
        results[1].DocumentCode.ShouldBe("DOC-2026-CONC0001");
        await qsClient.Received(1).SignPdfAsync(Arg.Any<QuickSignPdfRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IssueBillAsync_And_DownloadBillAsync_Should_Throw_AuthorizationException_For_Other_User()
    {
        var order = CreateCompletedOrder(customerId: Guid.NewGuid(), completedAt: DateTime.UtcNow.AddDays(-2));
        var (service, orderRepo, _, _, _, _) = CreateSut(currentUserId: Guid.NewGuid());

        orderRepo.GetAsync(order.Id, includeDetails: true, cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(order));

        await Should.ThrowAsync<AbpAuthorizationException>(() => service.IssueBillAsync(order.Id));
        await Should.ThrowAsync<AbpAuthorizationException>(() => service.DownloadBillAsync(order.Id));
    }

    [Fact]
    public async Task DownloadBillAsync_Should_Throw_BillNotIssued_When_Not_Issued()
    {
        var customerId = Guid.NewGuid();
        var order = CreateCompletedOrder(customerId: customerId, completedAt: DateTime.UtcNow.AddDays(-2));
        var (service, orderRepo, _, _, _, _) = CreateSut(currentUserId: customerId);

        orderRepo.GetAsync(order.Id, includeDetails: true, cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(order));

        var ex = await Should.ThrowAsync<BusinessException>(() => service.DownloadBillAsync(order.Id));
        ex.Code.ShouldBe(OrderDomainErrorCodes.BillNotIssued);
    }

    [Fact]
    public async Task DownloadBillAsync_Should_Throw_BillDownloadExpired_After_2Months()
    {
        var customerId = Guid.NewGuid();
        var order = CreateCompletedOrder(customerId: customerId, completedAt: DateTime.UtcNow.AddMonths(-3));
        var issuedAt = DateTime.UtcNow.AddMonths(-2).AddDays(-1);
        order.MarkBillIssued("doc-id-expired", "DOC-2026-EXPIRED1", issuedAt, issuedAt.AddMonths(2));

        var (service, orderRepo, _, qsClient, _, _) = CreateSut(currentUserId: customerId);
        orderRepo.GetAsync(order.Id, includeDetails: true, cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(order));

        var ex = await Should.ThrowAsync<BusinessException>(() => service.DownloadBillAsync(order.Id));
        ex.Code.ShouldBe(OrderDomainErrorCodes.BillDownloadExpired);
        await qsClient.DidNotReceive().DownloadDocumentByIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DownloadBillAsync_Should_Return_Pdf_Within_2Months()
    {
        var customerId = Guid.NewGuid();
        var order = CreateCompletedOrder(customerId: customerId, completedAt: DateTime.UtcNow.AddDays(-5));
        var issuedAt = DateTime.UtcNow.AddDays(-2);
        order.MarkBillIssued("doc-id-valid", "DOC-2026-VALID001", issuedAt, issuedAt.AddMonths(2));

        var expectedBytes = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D };
        var (service, orderRepo, _, qsClient, _, _) = CreateSut(currentUserId: customerId);
        orderRepo.GetAsync(order.Id, includeDetails: true, cancellationToken: Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(order));

        qsClient.DownloadDocumentByIdAsync("doc-id-valid", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QuickSignDownloadedFile(
                "doc-id-valid",
                "DOC-2026-VALID001",
                "signed.pdf",
                "application/pdf",
                expectedBytes)));

        var result = await service.DownloadBillAsync(order.Id);

        result.ContentBytes.ShouldBe(expectedBytes);
        result.ContentType.ShouldBe("application/pdf");
        result.DocumentCode.ShouldBe("DOC-2026-VALID001");
        result.FileName.ShouldBe("QuickBite_Bill_QB-2026-BILL01.pdf");
    }
}
