using System.Security.Claims;
using Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using OrderService.Controllers;
using OrderService.Data;
using OrderService.DTOs;
using OrderService.Models;
using OrderService.Repositories;
using OrderService.Security;
using OrderService.Services;

namespace PharmacyManagement.Tests;

[TestFixture]
public class OrderServiceTests
{
    private const string InternalKey = "TestInternalKey_1234567890!";

    private static OrderDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<OrderDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new OrderDbContext(options);
    }

    private static Mock<IPaymentServiceClient> CreateDefaultPaymentClientMock()
    {
        var mock = new Mock<IPaymentServiceClient>();
        mock.Setup(p => p.CancelOrderPaymentsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentCancelResult(true, false, false, null));
        return mock;
    }

    [Test]
    public async Task CartOperations_MergeQuantities_ValidateStock_AndDoNotDeductStockOrCreateOrders()
    {
        using var context = CreateDbContext();
        var repo = new OrderRepository(context);
        var inventoryClient = new Mock<IInventoryServiceClient>();
        var paymentClient = CreateDefaultPaymentClientMock();

        inventoryClient.Setup(c => c.GetDrugDetailsAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto
            {
                DrugId = 1,
                DrugName = "Paracetamol 500mg",
                Price = 10.00m,
                LatestPurchasePrice = 5.50m,
                Quantity = 10,
                IsAvailable = true,
                ExpiryDate = DateTime.UtcNow.AddMonths(6)
            });

        var service = new OrderServiceClass(repo, inventoryClient.Object, paymentClient.Object, NullLogger<OrderServiceClass>.Instance);

        // Add 3 units -> cart created, no placed order visible, no stock deducted
        var add1 = await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 3 });
        Assert.That(add1.StatusCode, Is.EqualTo(200));
        Assert.That(add1.Data!.Items.Count, Is.EqualTo(1));
        Assert.That(add1.Data.TotalAmount, Is.EqualTo(30.00m));
        Assert.That(await service.GetMyOrdersAsync(2), Is.Empty);
        Assert.That(await service.GetAllOrdersAsync(), Is.Empty);
        Assert.That(await service.GetOrderByIdAsync(add1.Data.CartId), Is.Null);
        Assert.That(await service.ValidateOrderAsync(add1.Data.CartId), Is.Null);
        Assert.That((await service.CancelOrderAsync(add1.Data.CartId, 2)).StatusCode, Is.EqualTo(404));
        inventoryClient.Verify(c => c.DeductStockAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()), Times.Never);

        // Add 4 more units of same DrugId -> merged to 7 (no duplicate item)
        var add2 = await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 4 });
        Assert.That(add2.StatusCode, Is.EqualTo(200));
        Assert.That(add2.Data!.Items.Count, Is.EqualTo(1));
        Assert.That(add2.Data.Items[0].Quantity, Is.EqualTo(7));
        Assert.That(add2.Data.TotalAmount, Is.EqualTo(70.00m));

        // Exceeding stock (7 + 5 = 12 > 10) -> rejected
        var tooMuch = await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 5 });
        Assert.That(tooMuch.Data, Is.Null);
        Assert.That(tooMuch.StatusCode, Is.EqualTo(400));

        // Remove item
        var itemId = add2.Data.Items[0].CartItemId;
        var removed = await service.RemoveCartItemAsync(2, itemId);
        Assert.That(removed.StatusCode, Is.EqualTo(200));
        Assert.That(removed.Data!.Items, Is.Empty);
        Assert.That(removed.Data.TotalAmount, Is.EqualTo(0m));

        // Add again and clear cart
        await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 2 });
        var cleared = await service.ClearCartAsync(2);
        Assert.That(cleared.StatusCode, Is.EqualTo(200));
        Assert.That(cleared.Data!.Items, Is.Empty);
    }

    [Test]
    public async Task CheckoutAsync_CreatesPendingOrderWithServerPrices_DeductsStock_AndClearsCart()
    {
        using var context = CreateDbContext();
        var repo = new OrderRepository(context);
        var inventoryClient = new Mock<IInventoryServiceClient>();
        var paymentClient = CreateDefaultPaymentClientMock();

        inventoryClient.Setup(c => c.GetDrugDetailsAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto
            {
                DrugId = 1,
                DrugName = "Paracetamol 500mg",
                Price = 12.50m,
                LatestPurchasePrice = 6.00m,
                Quantity = 50,
                IsAvailable = true,
                ExpiryDate = DateTime.UtcNow.AddMonths(12)
            });
        inventoryClient.Setup(c => c.DeductStockWithCostsAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InterServiceDeductStockResult
            {
                Success = true,
                DrugCosts = new List<InterServiceDeductedDrugCost>
                {
                    new() { DrugId = 1, Quantity = 4, TotalCost = 24.00m, UnitCost = 6.00m, HasUnknownCost = false }
                }
            });

        var service = new OrderServiceClass(repo, inventoryClient.Object, paymentClient.Object, NullLogger<OrderServiceClass>.Instance);

        // Empty cart checkout -> 400
        var emptyCheckout = await service.CheckoutAsync(2);
        Assert.That(emptyCheckout.StatusCode, Is.EqualTo(400));

        await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 4 });
        var checkout = await service.CheckoutAsync(2);

        Assert.That(checkout.StatusCode, Is.EqualTo(201));
        Assert.That(checkout.Data, Is.Not.Null);
        Assert.That(checkout.Data!.OrderStatus, Is.EqualTo(OrderStatuses.Pending));
        Assert.That(checkout.Data.PaymentStatus, Is.EqualTo(PaymentStatuses.Pending));
        Assert.That(checkout.Data.TotalAmount, Is.EqualTo(50.00m));
        Assert.That(checkout.Data.OrderItems[0].UnitCost, Is.EqualTo(6.00m));
        Assert.That(checkout.Data.OrderItems[0].TotalCost, Is.EqualTo(24.00m));

        // Cart is cleared after checkout
        var cartAfter = await service.GetCartAsync(2);
        Assert.That(cartAfter.Data!.Items, Is.Empty);
        inventoryClient.Verify(c => c.DeductStockWithCostsAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task CancelOrder_EnforcesOwnership_RejectsVerified_AndRestoresStockOnce()
    {
        using var context = CreateDbContext();
        var repo = new OrderRepository(context);
        var inventoryClient = new Mock<IInventoryServiceClient>();
        var paymentClient = CreateDefaultPaymentClientMock();

        inventoryClient.Setup(c => c.GetDrugDetailsAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto
            {
                DrugId = 1,
                DrugName = "Paracetamol",
                Price = 10m,
                LatestPurchasePrice = 5m,
                Quantity = 50,
                IsAvailable = true,
                ExpiryDate = DateTime.UtcNow.AddYears(1)
            });
        inventoryClient.Setup(c => c.DeductStockWithCostsAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InterServiceDeductStockResult
            {
                Success = true,
                DrugCosts = new List<InterServiceDeductedDrugCost>
                {
                    new() { DrugId = 1, Quantity = 4, TotalCost = 24.00m, UnitCost = 6.00m, HasUnknownCost = false }
                }
            });
        inventoryClient.Setup(c => c.ReleaseStockAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var service = new OrderServiceClass(repo, inventoryClient.Object, paymentClient.Object, NullLogger<OrderServiceClass>.Instance);
        await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 2 });
        var checkout = await service.CheckoutAsync(2);
        var orderId = checkout.Data!.OrderId;

        // Wrong doctor -> 403
        var wrongDoctor = await service.CancelOrderAsync(orderId, doctorId: 99);
        Assert.That(wrongDoctor.StatusCode, Is.EqualTo(403));

        // Valid cancel -> 200, OrderStatus=Cancelled, PaymentStatus=Cancelled, stock restored once
        var firstCancel = await service.CancelOrderAsync(orderId, doctorId: 2);
        Assert.That(firstCancel.StatusCode, Is.EqualTo(200));
        Assert.That(firstCancel.Data!.OrderStatus, Is.EqualTo(OrderStatuses.Cancelled));
        Assert.That(firstCancel.Data.PaymentStatus, Is.EqualTo(PaymentStatuses.Cancelled));
        paymentClient.Verify(p => p.CancelOrderPaymentsAsync(orderId, It.IsAny<CancellationToken>()), Times.Once);

        // Duplicate cancel -> 409 without restoring stock again
        var secondCancel = await service.CancelOrderAsync(orderId, doctorId: 2);
        Assert.That(secondCancel.StatusCode, Is.EqualTo(409));
        inventoryClient.Verify(c => c.ReleaseStockAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()), Times.Once);

        // Late payment confirmation on cancelled order -> 409 with WasCancelled = true
        var lateConfirm = await service.ConfirmPaymentAsync(orderId, "SIM-TXN-LATE");
        Assert.That(lateConfirm.StatusCode, Is.EqualTo(409));
        Assert.That(lateConfirm.Data!.WasCancelled, Is.True);

        // Verified order cannot be cancelled
        await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 1 });
        var order2 = (await service.CheckoutAsync(2)).Data!;
        var confirmed = await service.ConfirmPaymentAsync(order2.OrderId, "SIM-TXN-OK");
        Assert.That(confirmed.StatusCode, Is.EqualTo(200));

        var cancelVerified = await service.CancelOrderAsync(order2.OrderId, doctorId: 2);
        Assert.That(cancelVerified.StatusCode, Is.EqualTo(409));
    }

    [Test]
    public async Task CancelOrder_FailsWithoutMarkingCancelled_WhenStockRestorationFails()
    {
        using var context = CreateDbContext();
        var repo = new OrderRepository(context);
        var inventoryClient = new Mock<IInventoryServiceClient>();
        var paymentClient = CreateDefaultPaymentClientMock();

        inventoryClient.Setup(c => c.GetDrugDetailsAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto
            {
                DrugId = 1,
                DrugName = "Paracetamol",
                Price = 10m,
                Quantity = 50,
                IsAvailable = true,
                ExpiryDate = DateTime.UtcNow.AddYears(1)
            });
        inventoryClient.Setup(c => c.DeductStockWithCostsAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InterServiceDeductStockResult
            {
                Success = true,
                DrugCosts = new List<InterServiceDeductedDrugCost>
                {
                    new() { DrugId = 1, Quantity = 4, TotalCost = 24.00m, UnitCost = 6.00m, HasUnknownCost = false }
                }
            });
        inventoryClient.Setup(c => c.ReleaseStockAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var service = new OrderServiceClass(repo, inventoryClient.Object, paymentClient.Object, NullLogger<OrderServiceClass>.Instance);
        await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 2 });
        var created = await service.CheckoutAsync(2);

        var cancel = await service.CancelOrderAsync(created.Data!.OrderId, doctorId: 2);
        Assert.That(cancel.Data, Is.Null);
        Assert.That(cancel.StatusCode, Is.EqualTo(503));

        var orderInDb = await service.GetOrderByIdAsync(created.Data.OrderId);
        Assert.That(orderInDb!.OrderStatus, Is.EqualTo(OrderStatuses.Pending));
    }

    [Test]
    public async Task UpdateCartItem_ValidatesQuantityOwnershipExistence_AndRecalculatesTotal()
    {
        using var context = CreateDbContext();
        var repo = new OrderRepository(context);
        var inventoryClient = new Mock<IInventoryServiceClient>();
        var paymentClient = CreateDefaultPaymentClientMock();

        inventoryClient.Setup(c => c.GetDrugDetailsAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto
            {
                DrugId = 1,
                DrugName = "Paracetamol 500mg",
                Price = 10.00m,
                LatestPurchasePrice = 5.00m,
                Quantity = 50,
                IsAvailable = true,
                ExpiryDate = DateTime.UtcNow.AddMonths(6)
            });
        inventoryClient.Setup(c => c.GetDrugDetailsAsync(2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto
            {
                DrugId = 2,
                DrugName = "Ibuprofen 400mg",
                Price = 15.00m,
                LatestPurchasePrice = 8.00m,
                Quantity = 50,
                IsAvailable = true,
                ExpiryDate = DateTime.UtcNow.AddMonths(6)
            });

        var service = new OrderServiceClass(repo, inventoryClient.Object, paymentClient.Object, NullLogger<OrderServiceClass>.Instance);

        await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 2 }); // 2 * 10 = 20
        var cartResult = await service.AddToCartAsync(2, new AddToCartDto { DrugId = 2, Quantity = 1 }); // 1 * 15 = 15 -> total 35
        var item1Id = cartResult.Data!.Items.Single(i => i.DrugId == 1).CartItemId;

        // Invalid quantity <= 0 -> 400
        var invalidQty = await service.UpdateCartItemAsync(2, item1Id, new UpdateCartItemDto { Quantity = 0 });
        Assert.That(invalidQty.StatusCode, Is.EqualTo(400));
        Assert.That(invalidQty.Data, Is.Null);

        // Non-existent item -> 404
        var notFound = await service.UpdateCartItemAsync(2, 99999, new UpdateCartItemDto { Quantity = 5 });
        Assert.That(notFound.StatusCode, Is.EqualTo(404));
        Assert.That(notFound.Data, Is.Null);

        // Wrong doctor -> 403 Forbidden
        var forbidden = await service.UpdateCartItemAsync(99, item1Id, new UpdateCartItemDto { Quantity = 5 });
        Assert.That(forbidden.StatusCode, Is.EqualTo(403));
        Assert.That(forbidden.Data, Is.Null);

        // Valid update -> 200 OK, only specified item quantity updated, total recalculated from existing unit price
        var updated = await service.UpdateCartItemAsync(2, item1Id, new UpdateCartItemDto { Quantity = 4 });
        Assert.That(updated.StatusCode, Is.EqualTo(200));
        Assert.That(updated.Data, Is.Not.Null);
        Assert.That(updated.Data!.Items.Single(i => i.CartItemId == item1Id).Quantity, Is.EqualTo(4));
        Assert.That(updated.Data.Items.Single(i => i.DrugId == 2).Quantity, Is.EqualTo(1));
        Assert.That(updated.Data.TotalAmount, Is.EqualTo(55.00m)); // (4 * 10) + (1 * 15)

        // Controller unauthenticated -> 401
        var controller = new OrdersController(service)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var unauthRes = await controller.UpdateCartItem(item1Id, new UpdateCartItemDto { Quantity = 3 }) as ObjectResult;
        Assert.That(unauthRes?.StatusCode, Is.EqualTo(401));

        // Controller authenticated -> 200
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, "2"),
                    new Claim(ClaimTypes.Role, UserRoles.Doctor)
                }, "Bearer"))
            }
        };
        var okRes = await controller.UpdateCartItem(item1Id, new UpdateCartItemDto { Quantity = 3 }) as ObjectResult;
        Assert.That(okRes?.StatusCode, Is.EqualTo(200));
        var okBody = okRes!.Value as CartResponseDto;
        Assert.That(okBody!.TotalAmount, Is.EqualTo(45.00m)); // (3 * 10) + (1 * 15)
    }

    [Test]
    public async Task CurrentPendingWorkflow_BlocksSecondUnpaidCheckout_KeepsOrderPendingOnFailure_AndCancelsWithoutOrderId()
    {
        using var context = CreateDbContext();
        var repo = new OrderRepository(context);
        var inventoryClient = new Mock<IInventoryServiceClient>();
        var paymentClient = CreateDefaultPaymentClientMock();

        inventoryClient.Setup(c => c.GetDrugDetailsAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DrugValidationDto
            {
                DrugId = 1,
                DrugName = "Paracetamol 500mg",
                Price = 10.00m,
                LatestPurchasePrice = 5.00m,
                Quantity = 50,
                IsAvailable = true,
                ExpiryDate = DateTime.UtcNow.AddMonths(6)
            });
        inventoryClient.Setup(c => c.DeductStockWithCostsAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InterServiceDeductStockResult
            {
                Success = true,
                DrugCosts = new List<InterServiceDeductedDrugCost>
                {
                    new() { DrugId = 1, Quantity = 2, TotalCost = 10.00m, UnitCost = 5.00m, HasUnknownCost = false }
                }
            });
        inventoryClient.Setup(c => c.ReleaseStockAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var service = new OrderServiceClass(repo, inventoryClient.Object, paymentClient.Object, NullLogger<OrderServiceClass>.Instance);

        // No pending order initially -> 404
        Assert.That((await service.GetCurrentPendingOrderAsync(2)).StatusCode, Is.EqualTo(404));
        Assert.That((await service.CancelCurrentPendingOrderAsync(2)).StatusCode, Is.EqualTo(404));

        // 1. Checkout first order
        await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 2 });
        var firstCheckout = await service.CheckoutAsync(2);
        Assert.That(firstCheckout.StatusCode, Is.EqualTo(201));
        var firstOrderId = firstCheckout.Data!.OrderId;

        // 2. Second checkout while first order is still unpaid Pending -> 409 Conflict
        await service.AddToCartAsync(2, new AddToCartDto { DrugId = 1, Quantity = 1 });
        var secondCheckout = await service.CheckoutAsync(2);
        Assert.That(secondCheckout.StatusCode, Is.EqualTo(409));
        Assert.That(secondCheckout.Data, Is.Null);
        inventoryClient.Verify(c => c.DeductStockWithCostsAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()), Times.Once);

        // 3. Failed payment keeps order Pending and does NOT restore stock
        var failedSync = await service.SyncPaymentStatusAsync(firstOrderId, new InternalPaymentStatusUpdateDto { PaymentStatus = PaymentStatuses.Failed });
        Assert.That(failedSync.StatusCode, Is.EqualTo(200));
        inventoryClient.Verify(c => c.ReleaseStockAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()), Times.Never);

        var currentPending = await service.GetCurrentPendingOrderAsync(2);
        Assert.That(currentPending.StatusCode, Is.EqualTo(200));
        Assert.That(currentPending.Data!.OrderId, Is.EqualTo(firstOrderId));
        Assert.That(currentPending.Data.OrderStatus, Is.EqualTo(OrderStatuses.Pending));
        Assert.That(currentPending.Data.PaymentStatus, Is.EqualTo(PaymentStatuses.Failed));

        // 4. Cancel current pending order via controller without OrderId -> 200, stock restored once
        var controller = new OrdersController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, "2"),
                        new Claim(ClaimTypes.Role, UserRoles.Doctor)
                    }, "Bearer"))
                }
            }
        };

        var cancelRes = await controller.CancelCurrentPendingOrder() as ObjectResult;
        Assert.That(cancelRes?.StatusCode, Is.EqualTo(200));
        var cancelledDto = cancelRes!.Value as OrderResponseDto;
        Assert.That(cancelledDto!.OrderId, Is.EqualTo(firstOrderId));
        Assert.That(cancelledDto.OrderStatus, Is.EqualTo(OrderStatuses.Cancelled));
        Assert.That(cancelledDto.PaymentStatus, Is.EqualTo(PaymentStatuses.Cancelled));
        inventoryClient.Verify(c => c.ReleaseStockAsync(It.IsAny<InterServiceDeductStockRequest>(), It.IsAny<CancellationToken>()), Times.Once);

        // 5. After cancellation, doctor can checkout again
        var retryCheckout = await service.CheckoutAsync(2);
        Assert.That(retryCheckout.StatusCode, Is.EqualTo(201));
    }
}
