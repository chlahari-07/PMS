using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using OrderService.Controllers;
using OrderService.DTOs;
using OrderService.Models;
using OrderService.Repositories;
using OrderService.Services;
using PharmacyManagement.Common.Models;

namespace OrderService.Tests;

[TestFixture]
public class OrderServiceTests
{
    private Mock<IOrderRepository> _orderRepoMock = null!;
    private Mock<IInventoryServiceClient> _inventoryClientMock = null!;
    private Mock<ILogger<OrderServiceClass>> _loggerMock = null!;
    private OrderServiceClass _orderService = null!;

    [SetUp]
    public void SetUp()
    {
        _orderRepoMock = new Mock<IOrderRepository>();
        _inventoryClientMock = new Mock<IInventoryServiceClient>();
        _loggerMock = new Mock<ILogger<OrderServiceClass>>();
        _orderService = new OrderServiceClass(_orderRepoMock.Object, _inventoryClientMock.Object, _loggerMock.Object);
    }

    [Test]
    public async Task CreateOrderAsync_ValidOrder_UsesServerPriceDeductsStockAndSavesOrder()
    {
        // Arrange
        _inventoryClientMock.Setup(c => c.GetDrugDetailsAsync(1, default)).ReturnsAsync(new DrugValidationDto
        {
            DrugId = 1,
            DrugName = "Paracetamol 500mg",
            Price = 10.00m,
            Quantity = 50,
            IsAvailable = true,
            ExpiryDate = DateTime.UtcNow.AddYears(1)
        });
        _inventoryClientMock.Setup(c => c.GetLatestPurchasePriceAsync(1, default)).ReturnsAsync(5.50m);
        _inventoryClientMock.Setup(c => c.DeductStockAsync(It.IsAny<InterServiceDeductStockRequest>(), default)).ReturnsAsync(true);
        _orderRepoMock.Setup(r => r.CreateOrderAsync(It.IsAny<Order>())).ReturnsAsync((Order o) =>
        {
            o.OrderId = 101;
            return o;
        });

        var dto = new CreateOrderDto
        {
            Items = new List<CreateOrderItemDto>
            {
                new() { DrugId = 1, DrugName = "Spoofed", Quantity = 3, UnitPrice = 0.01m }
            }
        };

        // Act
        var result = await _orderService.CreateOrderAsync(2, dto);

        // Assert
        Assert.That(result.Success, Is.True);
        Assert.That(result.Data, Is.Not.Null);
        Assert.That(result.Data!.TotalAmount, Is.EqualTo(30.00m)); // Uses server price 10.00 * 3
        Assert.That(result.Data.OrderItems[0].DrugName, Is.EqualTo("Paracetamol 500mg"));
        Assert.That(result.Data.OrderItems[0].PurchasePrice, Is.EqualTo(5.50m));
        Assert.That(result.Data.Status, Is.EqualTo(OrderStatuses.Pending));
        _inventoryClientMock.Verify(c => c.DeductStockAsync(
            It.Is<InterServiceDeductStockRequest>(req => req.Items.Count == 1 && req.Items[0].DrugId == 1 && req.Items[0].Quantity == 3),
            default), Times.Once);
    }

    [Test]
    public async Task CreateOrderAsync_InvalidDrugId_ReturnsFailureWithoutDeductingStock()
    {
        // Arrange
        _inventoryClientMock.Setup(c => c.GetDrugDetailsAsync(999, default)).ReturnsAsync((DrugValidationDto?)null);

        var dto = new CreateOrderDto
        {
            Items = new List<CreateOrderItemDto>
            {
                new() { DrugId = 999, DrugName = "Unknown", Quantity = 1, UnitPrice = 10m }
            }
        };

        // Act
        var result = await _orderService.CreateOrderAsync(2, dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("does not exist"));
        _inventoryClientMock.Verify(c => c.DeductStockAsync(It.IsAny<InterServiceDeductStockRequest>(), default), Times.Never);
    }

    [Test]
    public async Task CreateOrderAsync_InsufficientStock_ReturnsFailureWithoutDeducting()
    {
        // Arrange
        _inventoryClientMock.Setup(c => c.GetDrugDetailsAsync(1, default)).ReturnsAsync(new DrugValidationDto
        {
            DrugId = 1,
            DrugName = "Paracetamol",
            Price = 10m,
            Quantity = 2,
            IsAvailable = true,
            ExpiryDate = DateTime.UtcNow.AddYears(1)
        });

        var dto = new CreateOrderDto
        {
            Items = new List<CreateOrderItemDto> { new() { DrugId = 1, DrugName = "Paracetamol", Quantity = 5, UnitPrice = 10m } }
        };

        // Act
        var result = await _orderService.CreateOrderAsync(2, dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("Insufficient stock"));
        _inventoryClientMock.Verify(c => c.DeductStockAsync(It.IsAny<InterServiceDeductStockRequest>(), default), Times.Never);
    }

    [Test]
    public async Task CreateOrderAsync_ExpiredMedicine_ReturnsFailureWithoutDeducting()
    {
        // Arrange
        _inventoryClientMock.Setup(c => c.GetDrugDetailsAsync(6, default)).ReturnsAsync(new DrugValidationDto
        {
            DrugId = 6,
            DrugName = "Expired Aspirin",
            Price = 5m,
            Quantity = 50,
            IsAvailable = true,
            ExpiryDate = DateTime.UtcNow.AddDays(-1)
        });

        var dto = new CreateOrderDto
        {
            Items = new List<CreateOrderItemDto> { new() { DrugId = 6, DrugName = "Expired Aspirin", Quantity = 2, UnitPrice = 5m } }
        };

        // Act
        var result = await _orderService.CreateOrderAsync(2, dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("expired"));
        _inventoryClientMock.Verify(c => c.DeductStockAsync(It.IsAny<InterServiceDeductStockRequest>(), default), Times.Never);
    }

    [Test]
    public async Task CreateOrderAsync_DuplicateDrugIdsExceedingStock_AggregatesAndRejects()
    {
        // Arrange
        _inventoryClientMock.Setup(c => c.GetDrugDetailsAsync(1, default)).ReturnsAsync(new DrugValidationDto
        {
            DrugId = 1,
            DrugName = "Paracetamol",
            Price = 10m,
            Quantity = 5,
            IsAvailable = true,
            ExpiryDate = DateTime.UtcNow.AddYears(1)
        });

        var dto = new CreateOrderDto
        {
            Items = new List<CreateOrderItemDto>
            {
                new() { DrugId = 1, DrugName = "Paracetamol", Quantity = 3, UnitPrice = 10m },
                new() { DrugId = 1, DrugName = "Paracetamol", Quantity = 4, UnitPrice = 10m }
            }
        };

        // Act
        var result = await _orderService.CreateOrderAsync(2, dto);

        // Assert
        Assert.That(result.Success, Is.False);
        Assert.That(result.Message, Does.Contain("Requested: 7"));
        _inventoryClientMock.Verify(c => c.DeductStockAsync(It.IsAny<InterServiceDeductStockRequest>(), default), Times.Never);
    }

    [Test]
    public async Task CreateOrderAsync_FailedStockDeduction_DoesNotCreateOrder()
    {
        // Arrange
        _inventoryClientMock.Setup(c => c.GetDrugDetailsAsync(1, default)).ReturnsAsync(new DrugValidationDto
        {
            DrugId = 1,
            DrugName = "Paracetamol",
            Price = 10m,
            Quantity = 20,
            IsAvailable = true,
            ExpiryDate = DateTime.UtcNow.AddYears(1)
        });
        _inventoryClientMock.Setup(c => c.DeductStockAsync(It.IsAny<InterServiceDeductStockRequest>(), default)).ReturnsAsync(false);

        var dto = new CreateOrderDto
        {
            Items = new List<CreateOrderItemDto> { new() { DrugId = 1, DrugName = "Paracetamol", Quantity = 2, UnitPrice = 10m } }
        };

        // Act
        var result = await _orderService.CreateOrderAsync(2, dto);

        // Assert
        Assert.That(result.Success, Is.False);
        _orderRepoMock.Verify(r => r.CreateOrderAsync(It.IsAny<Order>()), Times.Never);
    }

    [Test]
    public async Task VerifyOrderAsync_PendingTransitionsToVerified_AndRejectsInvalidStates()
    {
        // Arrange
        var pendingOrder = new Order { OrderId = 1, Status = OrderStatuses.Pending };
        var cartOrder = new Order { OrderId = 2, Status = OrderStatuses.Cart };
        var verifiedOrder = new Order { OrderId = 3, Status = OrderStatuses.Verified };

        _orderRepoMock.Setup(r => r.GetOrderByIdAsync(1)).ReturnsAsync(pendingOrder);
        _orderRepoMock.Setup(r => r.GetOrderByIdAsync(2)).ReturnsAsync(cartOrder);
        _orderRepoMock.Setup(r => r.GetOrderByIdAsync(3)).ReturnsAsync(verifiedOrder);

        // Act
        var okResult = await _orderService.VerifyOrderAsync(1);
        var cartResult = await _orderService.VerifyOrderAsync(2);
        var alreadyVerifiedResult = await _orderService.VerifyOrderAsync(3);

        // Assert
        Assert.That(okResult.Success, Is.True);
        Assert.That(okResult.Data!.Status, Is.EqualTo(OrderStatuses.Verified));
        Assert.That(cartResult.Success, Is.False);
        Assert.That(alreadyVerifiedResult.Success, Is.False);
    }

    [Test]
    public async Task MarkOrderAsPickedUpAsync_AndUpdateOrderStatus_EnforceWorkflowTransitions()
    {
        // Arrange
        var verifiedOrder = new Order { OrderId = 1, Status = OrderStatuses.Verified };
        var pendingOrder = new Order { OrderId = 2, Status = OrderStatuses.Pending };

        _orderRepoMock.Setup(r => r.GetOrderByIdAsync(1)).ReturnsAsync(verifiedOrder);
        _orderRepoMock.Setup(r => r.GetOrderByIdAsync(2)).ReturnsAsync(pendingOrder);

        // Act
        var pickupResult = await _orderService.MarkOrderAsPickedUpAsync(1);
        var skipVerifyResult = await _orderService.UpdateOrderStatusAsync(2, OrderStatuses.PickedUp);

        // Assert
        Assert.That(pickupResult.Success, Is.True);
        Assert.That(pickupResult.Data!.Status, Is.EqualTo(OrderStatuses.PickedUp));
        Assert.That(skipVerifyResult.Success, Is.False);
        Assert.That(pendingOrder.Status, Is.EqualTo(OrderStatuses.Pending));
    }

    [Test]
    public async Task CancelOrderAsync_PendingRestoresStock_PickedUpAndAlreadyCancelledAreRejected()
    {
        // Arrange
        var pendingOrder = new Order
        {
            OrderId = 1,
            Status = OrderStatuses.Pending,
            OrderItems = new List<OrderItem> { new() { DrugId = 1, Quantity = 4 } }
        };
        var pickedUpOrder = new Order { OrderId = 2, Status = OrderStatuses.PickedUp };
        var cancelledOrder = new Order
        {
            OrderId = 3,
            Status = OrderStatuses.Cancelled,
            OrderItems = new List<OrderItem> { new() { DrugId = 1, Quantity = 2 } }
        };

        _orderRepoMock.Setup(r => r.GetOrderByIdAsync(1)).ReturnsAsync(pendingOrder);
        _orderRepoMock.Setup(r => r.GetOrderByIdAsync(2)).ReturnsAsync(pickedUpOrder);
        _orderRepoMock.Setup(r => r.GetOrderByIdAsync(3)).ReturnsAsync(cancelledOrder);
        _inventoryClientMock.Setup(c => c.ReleaseStockAsync(It.IsAny<InterServiceDeductStockRequest>(), default)).ReturnsAsync(true);

        // Act
        var cancelPending = await _orderService.CancelOrderAsync(1);
        var cancelPickedUp = await _orderService.CancelOrderAsync(2);
        var cancelAgain = await _orderService.CancelOrderAsync(3);

        // Assert
        Assert.That(cancelPending.Success, Is.True);
        Assert.That(cancelPending.Data!.Status, Is.EqualTo(OrderStatuses.Cancelled));
        Assert.That(cancelPickedUp.Success, Is.False);
        Assert.That(cancelAgain.Success, Is.False);
        _inventoryClientMock.Verify(c => c.ReleaseStockAsync(It.IsAny<InterServiceDeductStockRequest>(), default), Times.Once);
    }

    [Test]
    public async Task OrdersController_DoctorOwnershipRestrictions_ReturnForbiddenForOtherDoctorsOrder()
    {
        // Arrange
        _orderRepoMock.Setup(r => r.GetOrderByIdAsync(5)).ReturnsAsync(new Order
        {
            OrderId = 5,
            DoctorID = 99,
            Status = OrderStatuses.Pending
        });

        var controller = new OrdersController(_orderService);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, "2"),
                    new Claim(ClaimTypes.Role, UserRoles.Doctor)
                }, "TestAuth"))
            }
        };

        // Act
        var getResult = await controller.GetOrderById(5) as ObjectResult;
        var cancelResult = await controller.CancelOrder(5) as ObjectResult;

        // Assert
        Assert.That(getResult, Is.Not.Null);
        Assert.That(getResult!.StatusCode, Is.EqualTo(StatusCodes.Status403Forbidden));
        Assert.That(cancelResult, Is.Not.Null);
        Assert.That(cancelResult!.StatusCode, Is.EqualTo(StatusCodes.Status403Forbidden));
    }
}
