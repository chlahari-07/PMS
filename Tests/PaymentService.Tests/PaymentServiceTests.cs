using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using PaymentService.DTOs;
using PaymentService.Models;
using PaymentService.Repositories;
using PaymentService.Services;
using PharmacyManagement.Common.Models;

namespace PaymentService.Tests;

[TestFixture]
public class PaymentServiceTests
{
    private Mock<IPaymentRepository> _paymentRepoMock = null!;
    private Mock<IOrderServiceClient> _orderClientMock = null!;
    private Mock<ILogger<PaymentServiceClass>> _loggerMock = null!;
    private PaymentServiceClass _paymentService = null!;

    [SetUp]
    public void SetUp()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _orderClientMock = new Mock<IOrderServiceClient>();
        _loggerMock = new Mock<ILogger<PaymentServiceClass>>();
        _paymentService = new PaymentServiceClass(_paymentRepoMock.Object, _orderClientMock.Object, _loggerMock.Object);
    }

    [Test]
    public async Task ProcessPaymentAsync_ValidPendingOrder_CompletesPaymentAndVerifiesOrder()
    {
        // Arrange
        _orderClientMock.Setup(c => c.GetOrderForValidationAsync(10, default)).ReturnsAsync(new OrderLookupResult
        {
            Found = true,
            Order = new OrderValidationResultDto
            {
                OrderId = 10,
                DoctorID = 2,
                TotalAmount = 50.00m,
                Status = OrderStatuses.Pending
            }
        });
        _paymentRepoMock.Setup(r => r.GetByOrderIdAsync(10)).ReturnsAsync((Payment?)null);
        _paymentRepoMock.Setup(r => r.AddAsync(It.IsAny<Payment>())).ReturnsAsync((Payment p) =>
        {
            p.PaymentId = 1;
            return p;
        });
        _orderClientMock.Setup(c => c.UpdateOrderStatusToVerifiedAsync(10, default)).ReturnsAsync(true);

        var recordedStatuses = new List<string>();
        _paymentRepoMock
            .Setup(r => r.UpdateAsync(It.IsAny<Payment>()))
            .Callback<Payment>(p => recordedStatuses.Add(p.PaymentStatus))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _paymentService.ProcessPaymentAsync(new ProcessPaymentDto
        {
            OrderId = 10,
            Amount = 50.00m,
            PaymentMethod = "UPI"
        });

        // Assert
        Assert.That(result.Success, Is.True);
        Assert.That(result.Data, Is.Not.Null);
        Assert.That(result.Data!.PaymentStatus, Is.EqualTo(PaymentStatuses.Completed));
        Assert.That(recordedStatuses, Does.Contain(PaymentStatuses.Completed));
        _orderClientMock.Verify(c => c.UpdateOrderStatusToVerifiedAsync(10, default), Times.Once);
    }

    [Test]
    public async Task ProcessPaymentAsync_NonexistentOrder_ReturnsFailure()
    {
        // Arrange
        _orderClientMock.Setup(c => c.GetOrderForValidationAsync(999, default)).ReturnsAsync(new OrderLookupResult
        {
            Found = false,
            ServiceUnavailable = false,
            ErrorMessage = "Order 999 does not exist."
        });

        // Act
        var result = await _paymentService.ProcessPaymentAsync(new ProcessPaymentDto
        {
            OrderId = 999,
            Amount = 25.00m,
            PaymentMethod = "CreditCard"
        });

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("does not exist"));
        _paymentRepoMock.Verify(r => r.AddAsync(It.IsAny<Payment>()), Times.Never);
    }

    [Test]
    public async Task ProcessPaymentAsync_IncorrectAmount_ReturnsFailure()
    {
        // Arrange
        _orderClientMock.Setup(c => c.GetOrderForValidationAsync(10, default)).ReturnsAsync(new OrderLookupResult
        {
            Found = true,
            Order = new OrderValidationResultDto
            {
                OrderId = 10,
                DoctorID = 2,
                TotalAmount = 50.00m,
                Status = OrderStatuses.Pending
            }
        });

        // Act
        var result = await _paymentService.ProcessPaymentAsync(new ProcessPaymentDto
        {
            OrderId = 10,
            Amount = 40.00m,
            PaymentMethod = "CreditCard"
        });

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("does not match"));
        _paymentRepoMock.Verify(r => r.AddAsync(It.IsAny<Payment>()), Times.Never);
    }

    [Test]
    public async Task ProcessPaymentAsync_DuplicateCompletedPayment_ReturnsFailure()
    {
        // Arrange
        _orderClientMock.Setup(c => c.GetOrderForValidationAsync(10, default)).ReturnsAsync(new OrderLookupResult
        {
            Found = true,
            Order = new OrderValidationResultDto
            {
                OrderId = 10,
                DoctorID = 2,
                TotalAmount = 50.00m,
                Status = OrderStatuses.Pending
            }
        });
        _paymentRepoMock.Setup(r => r.GetByOrderIdAsync(10)).ReturnsAsync(new Payment
        {
            PaymentId = 5,
            OrderId = 10,
            Amount = 50.00m,
            PaymentStatus = PaymentStatuses.Completed
        });

        // Act
        var result = await _paymentService.ProcessPaymentAsync(new ProcessPaymentDto
        {
            OrderId = 10,
            Amount = 50.00m,
            PaymentMethod = "UPI"
        });

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("already been completed"));
        _orderClientMock.Verify(c => c.UpdateOrderStatusToVerifiedAsync(It.IsAny<int>(), default), Times.Never);
    }

    [TestCase(OrderStatuses.Cart)]
    [TestCase(OrderStatuses.Verified)]
    [TestCase(OrderStatuses.PickedUp)]
    [TestCase(OrderStatuses.Cancelled)]
    public async Task ProcessPaymentAsync_InvalidOrderStatus_ReturnsFailure(string invalidStatus)
    {
        // Arrange
        _orderClientMock.Setup(c => c.GetOrderForValidationAsync(10, default)).ReturnsAsync(new OrderLookupResult
        {
            Found = true,
            Order = new OrderValidationResultDto
            {
                OrderId = 10,
                DoctorID = 2,
                TotalAmount = 50.00m,
                Status = invalidStatus
            }
        });

        // Act
        var result = await _paymentService.ProcessPaymentAsync(new ProcessPaymentDto
        {
            OrderId = 10,
            Amount = 50.00m,
            PaymentMethod = "UPI"
        });

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("Only Pending orders can be paid"));
        _paymentRepoMock.Verify(r => r.AddAsync(It.IsAny<Payment>()), Times.Never);
    }

    [Test]
    public async Task ProcessPaymentAsync_OrderServiceUnavailable_ReturnsFailureWithoutCreatingPayment()
    {
        // Arrange
        _orderClientMock.Setup(c => c.GetOrderForValidationAsync(10, default)).ReturnsAsync(new OrderLookupResult
        {
            Found = false,
            ServiceUnavailable = true,
            ErrorMessage = "OrderService is currently unavailable."
        });

        // Act
        var result = await _paymentService.ProcessPaymentAsync(new ProcessPaymentDto
        {
            OrderId = 10,
            Amount = 50.00m,
            PaymentMethod = "UPI"
        });

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("unavailable"));
        _paymentRepoMock.Verify(r => r.AddAsync(It.IsAny<Payment>()), Times.Never);
    }

    [Test]
    public async Task SimulatePaymentAsync_OrderVerificationFails_CompensatesPaymentToFailed()
    {
        // Arrange
        _orderClientMock.Setup(c => c.GetOrderForValidationAsync(10, default)).ReturnsAsync(new OrderLookupResult
        {
            Found = true,
            Order = new OrderValidationResultDto
            {
                OrderId = 10,
                DoctorID = 2,
                TotalAmount = 50.00m,
                Status = OrderStatuses.Pending
            }
        });
        _paymentRepoMock.Setup(r => r.GetByOrderIdAsync(10)).ReturnsAsync((Payment?)null);

        Payment? persistedPayment = null;
        _paymentRepoMock.Setup(r => r.AddAsync(It.IsAny<Payment>())).ReturnsAsync((Payment p) =>
        {
            p.PaymentId = 77;
            persistedPayment = p;
            return p;
        });
        _orderClientMock.Setup(c => c.UpdateOrderStatusToVerifiedAsync(10, default)).ReturnsAsync(false);

        // Act
        var result = await _paymentService.SimulatePaymentAsync(new SimulatePaymentDto
        {
            OrderId = 10,
            Amount = 50.00m,
            PaymentMethod = "UPI",
            SimulateFailure = false
        });

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(persistedPayment, Is.Not.Null);
        Assert.That(persistedPayment!.PaymentStatus, Is.EqualTo(PaymentStatuses.Failed));
        _paymentRepoMock.Verify(r => r.UpdateAsync(It.Is<Payment>(p => p.PaymentStatus == PaymentStatuses.Failed)), Times.Once);
        _paymentRepoMock.Verify(r => r.UpdateAsync(It.Is<Payment>(p => p.PaymentStatus == PaymentStatuses.Completed)), Times.Never);
    }

    [Test]
    public async Task SimulatePaymentAsync_SimulateFailureTrue_RecordsFailedPaymentAndDoesNotVerifyOrder()
    {
        // Arrange
        _orderClientMock.Setup(c => c.GetOrderForValidationAsync(10, default)).ReturnsAsync(new OrderLookupResult
        {
            Found = true,
            Order = new OrderValidationResultDto
            {
                OrderId = 10,
                DoctorID = 2,
                TotalAmount = 50.00m,
                Status = OrderStatuses.Pending
            }
        });
        _paymentRepoMock.Setup(r => r.GetByOrderIdAsync(10)).ReturnsAsync((Payment?)null);
        _paymentRepoMock.Setup(r => r.AddAsync(It.IsAny<Payment>())).ReturnsAsync((Payment p) => p);

        // Act
        var result = await _paymentService.SimulatePaymentAsync(new SimulatePaymentDto
        {
            OrderId = 10,
            Amount = 50.00m,
            PaymentMethod = "CreditCard",
            SimulateFailure = true
        });

        // Assert
        Assert.That(result.Success, Is.False);
        _paymentRepoMock.Verify(r => r.AddAsync(It.Is<Payment>(p => p.PaymentStatus == PaymentStatuses.Failed)), Times.Once);
        _orderClientMock.Verify(c => c.UpdateOrderStatusToVerifiedAsync(It.IsAny<int>(), default), Times.Never);
    }
}
