using Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using PaymentService.Data;
using PaymentService.DTOs;
using PaymentService.Models;
using PaymentService.Repositories;
using PaymentService.Services;

namespace PharmacyManagement.Tests;

[TestFixture]
public class PaymentServiceTests
{
    private static PaymentDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new PaymentDbContext(options);
    }

    private static PaymentServiceClass CreateService(
        PaymentRepository repo,
        IOrderServiceClient orderClient,
        string? envName = null)
    {
        var env = new TestHostEnvironment { EnvironmentName = envName ?? Environments.Development };
        return new PaymentServiceClass(repo, orderClient, env, NullLogger<PaymentServiceClass>.Instance);
    }

    [Test]
    public async Task SimulatePayment_RetrievesServerAmount_EnforcesOwnership_AndPreventsDuplicates()
    {
        using var context = CreateDbContext();
        var repo = new PaymentRepository(context);
        var orderClient = new Mock<IOrderServiceClient>();

        orderClient.Setup(c => c.GetCurrentPendingOrderForDoctorAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderLookupResult(true, false, false, new OrderValidationResultDto
            {
                OrderId = 11,
                DoctorID = 2,
                TotalAmount = 100.00m,
                OrderStatus = OrderStatuses.Pending,
                PaymentStatus = PaymentStatuses.Pending
            }, null));

        orderClient.Setup(c => c.GetCurrentPendingOrderForDoctorAsync(99, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderLookupResult(false, true, false, null, "No pending unpaid order found for doctor 99."));

        orderClient.Setup(c => c.GetOrderForValidationAsync(11, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderLookupResult(true, false, false, new OrderValidationResultDto
            {
                OrderId = 11,
                DoctorID = 2,
                TotalAmount = 100.00m,
                OrderStatus = OrderStatuses.Pending,
                PaymentStatus = PaymentStatuses.Pending
            }, null));

        orderClient.Setup(c => c.ConfirmOrderPaymentAsync(11, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderVerificationResult(true, false, false, null));

        var service = CreateService(repo, orderClient.Object);

        // Doctor with no pending order -> 404
        var noPendingOrder = await service.SimulatePaymentAsync(new SimulatePaymentRequest
        {
            PaymentMethod = "Card",
            Outcome = "Success"
        }, callerUserId: 99, callerRole: UserRoles.Doctor);
        Assert.That(noPendingOrder.StatusCode, Is.EqualTo(404));

        // Valid payment -> uses OrderService's TotalAmount (100.00), returns 6-property DTO, PaymentStatus = Successful
        var success = await service.SimulatePaymentAsync(new SimulatePaymentRequest
        {
            PaymentMethod = "Card",
            Outcome = "Success"
        }, callerUserId: 2, callerRole: UserRoles.Doctor);
        Assert.That(success.Data, Is.Not.Null);
        Assert.That(success.StatusCode, Is.EqualTo(200));
        Assert.That(success.Data!.OrderId, Is.EqualTo(11));
        Assert.That(success.Data.Amount, Is.EqualTo(100.00m));
        Assert.That(success.Data.PaymentStatus, Is.EqualTo(PaymentStatuses.Successful));
        orderClient.Verify(c => c.ConfirmOrderPaymentAsync(11, It.IsAny<CancellationToken>()), Times.Once);

        // Duplicate successful payment -> 409 Conflict, no second Payment record
        var duplicate = await service.SimulatePaymentAsync(new SimulatePaymentRequest
        {
            PaymentMethod = "UPI",
            Outcome = "Success"
        }, callerUserId: 2, callerRole: UserRoles.Doctor);
        Assert.That(duplicate.Data, Is.Null);
        Assert.That(duplicate.StatusCode, Is.EqualTo(409));
        Assert.That(await context.Payments.CountAsync(), Is.EqualTo(1));

        // Ownership checks on GET order/{orderId} & my-payments
        var otherDoctorGet = await service.GetPaymentByOrderIdAsync(11, callerUserId: 99, callerRole: UserRoles.Doctor);
        Assert.That(otherDoctorGet.StatusCode, Is.EqualTo(403));

        var ownerGet = await service.GetPaymentByOrderIdAsync(11, callerUserId: 2, callerRole: UserRoles.Doctor);
        Assert.That(ownerGet.StatusCode, Is.EqualTo(200));

        orderClient.Setup(c => c.GetOrderIdsForDoctorAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DoctorOrderIdsResult(true, false, new List<int> { 11 }, null));

        var myPayments = await service.GetMyPaymentsAsync(2);
        Assert.That(myPayments.StatusCode, Is.EqualTo(200));
        Assert.That(myPayments.Data!.Count(), Is.EqualTo(1));
    }

    [Test]
    public async Task FailedPayment_RetryUpdatesSameRecord_AndCancelledOrderCannotBeVerified()
    {
        using var context = CreateDbContext();
        var repo = new PaymentRepository(context);
        var orderClient = new Mock<IOrderServiceClient>();

        orderClient.Setup(c => c.GetCurrentPendingOrderForDoctorAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderLookupResult(true, false, false, new OrderValidationResultDto
            {
                OrderId = 12,
                DoctorID = 2,
                TotalAmount = 75.00m,
                OrderStatus = OrderStatuses.Pending,
                PaymentStatus = PaymentStatuses.Pending
            }, null));

        orderClient.Setup(c => c.SyncPaymentStatusAsync(12, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderVerificationResult(true, false, false, null));

        orderClient.Setup(c => c.ConfirmOrderPaymentAsync(12, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderVerificationResult(true, false, false, null));

        var service = CreateService(repo, orderClient.Object);

        // 1. Simulate failure -> creates 1 Payment row with PaymentStatus = Failed
        var failed = await service.SimulatePaymentAsync(new SimulatePaymentRequest
        {
            PaymentMethod = "UPI",
            Outcome = "Failure"
        }, callerUserId: 2, callerRole: UserRoles.Doctor);
        Assert.That(failed.StatusCode, Is.EqualTo(200));
        Assert.That(failed.Data!.PaymentStatus, Is.EqualTo(PaymentStatuses.Failed));
        var originalPaymentId = failed.Data.PaymentId;
        orderClient.Verify(c => c.SyncPaymentStatusAsync(12, PaymentStatuses.Failed, It.IsAny<CancellationToken>()), Times.Once);

        // 2. Retry with different method & Success -> updates the SAME PaymentId (no duplicate row)
        var retry = await service.SimulatePaymentAsync(new SimulatePaymentRequest
        {
            PaymentMethod = "Card",
            Outcome = "Success"
        }, callerUserId: 2, callerRole: UserRoles.Doctor);
        Assert.That(retry.StatusCode, Is.EqualTo(200));
        Assert.That(retry.Data!.PaymentId, Is.EqualTo(originalPaymentId));
        Assert.That(retry.Data.PaymentMethod, Is.EqualTo("Card"));
        Assert.That(retry.Data.PaymentStatus, Is.EqualTo(PaymentStatuses.Successful));
        Assert.That(await context.Payments.CountAsync(), Is.EqualTo(1));

        // 3. Cancelled order cannot be paid or reactivated
        orderClient.Setup(c => c.GetCurrentPendingOrderForDoctorAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderLookupResult(true, false, false, new OrderValidationResultDto
            {
                OrderId = 13,
                DoctorID = 2,
                TotalAmount = 40.00m,
                OrderStatus = OrderStatuses.Cancelled,
                PaymentStatus = PaymentStatuses.Cancelled
            }, null));

        var cancelledOrderPay = await service.SimulatePaymentAsync(new SimulatePaymentRequest
        {
            PaymentMethod = "UPI",
            Outcome = "Success"
        }, callerUserId: 2, callerRole: UserRoles.Doctor);
        Assert.That(cancelledOrderPay.StatusCode, Is.EqualTo(409));

        // 4. Concurrent late success when OrderService confirms order was just cancelled -> marks Payment Cancelled (not Successful)
        orderClient.Setup(c => c.GetCurrentPendingOrderForDoctorAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderLookupResult(true, false, false, new OrderValidationResultDto
            {
                OrderId = 14,
                DoctorID = 2,
                TotalAmount = 55.00m,
                OrderStatus = OrderStatuses.Pending,
                PaymentStatus = PaymentStatuses.Pending
            }, null));

        orderClient.Setup(c => c.ConfirmOrderPaymentAsync(14, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderVerificationResult(false, true, false, "Order 14 is already Cancelled."));

        var lateSuccess = await service.SimulatePaymentAsync(new SimulatePaymentRequest
        {
            PaymentMethod = "UPI",
            Outcome = "Success"
        }, callerUserId: 2, callerRole: UserRoles.Doctor);
        Assert.That(lateSuccess.StatusCode, Is.EqualTo(409));
        var saved14 = await repo.GetByOrderIdAsync(14);
        Assert.That(saved14!.PaymentStatus, Is.EqualTo(PaymentStatuses.Cancelled));
    }

    [Test]
    public async Task CancelOrderPaymentsInternal_UpdatesFailedPaymentToCancelled_AndBlocksPaidOrder()
    {
        using var context = CreateDbContext();
        var repo = new PaymentRepository(context);
        var orderClient = new Mock<IOrderServiceClient>();
        var service = CreateService(repo, orderClient.Object);

        await repo.AddAsync(new PaymentService.Models.Payment
        {
            OrderId = 20,
            Amount = 25m,
            PaymentMethod = "UPI",
            PaymentStatus = PaymentStatuses.Failed
        });

        var cancelUnpaid = await service.CancelPaymentsForOrderInternalAsync(20);
        Assert.That(cancelUnpaid.StatusCode, Is.EqualTo(200));
        Assert.That((await repo.GetByOrderIdAsync(20))!.PaymentStatus, Is.EqualTo(PaymentStatuses.Cancelled));

        await repo.AddAsync(new PaymentService.Models.Payment
        {
            OrderId = 21,
            Amount = 30m,
            PaymentMethod = "CreditCard",
            PaymentStatus = PaymentStatuses.Successful
        });

        var cancelPaid = await service.CancelPaymentsForOrderInternalAsync(21);
        Assert.That(cancelPaid.StatusCode, Is.EqualTo(409));
    }

    [Test]
    public async Task SimulatePayment_ValidatesPaymentMethodAndOutcome_IgnoreCase()
    {
        static bool IsValidRequest(string method, string outcome)
        {
            var req = new SimulatePaymentRequest
            {
                PaymentMethod = method,
                Outcome = outcome
            };
            var results = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            return System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
                req,
                new System.ComponentModel.DataAnnotations.ValidationContext(req),
                results,
                validateAllProperties: true);
        }

        Assert.That(IsValidRequest("UPI", "success"), Is.True);
        Assert.That(IsValidRequest("Net Banking", "failure"), Is.True);
        Assert.That(IsValidRequest("Netbanking", "failure"), Is.True);
        Assert.That(IsValidRequest("card", "SUCCESS"), Is.True);
        Assert.That(IsValidRequest("Card", "Failure"), Is.True);
        Assert.That(IsValidRequest("Cash", "success"), Is.True);
        Assert.That(IsValidRequest("upi", "Success"), Is.True);

        Assert.That(IsValidRequest("CreditCard", "success"), Is.False);
        Assert.That(IsValidRequest("Bitcoin", "success"), Is.False);
        Assert.That(IsValidRequest("UPI", "Pending"), Is.False);

        using var context = CreateDbContext();
        var repo = new PaymentRepository(context);
        var orderClient = new Mock<IOrderServiceClient>();
        var service = CreateService(repo, orderClient.Object);

        var invalidMethod = await service.SimulatePaymentAsync(new SimulatePaymentRequest
        {
            PaymentMethod = "Bitcoin",
            Outcome = "success"
        }, callerUserId: 2, callerRole: UserRoles.Doctor);
        Assert.That(invalidMethod.StatusCode, Is.EqualTo(400));
    }
}
