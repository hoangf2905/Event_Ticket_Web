using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EventGO.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EventGO.Tests;

public sealed class OrderCreationApiTests : IAsyncLifetime
{
    private readonly ReservationApiTestHost host = new();
    public ValueTask InitializeAsync() => host.InitializeAsync();
    public ValueTask DisposeAsync() => host.DisposeAsync();

    private static object Request(Guid reservationId) => new
    {
        reservationId, customerName = "Buyer", customerEmail = "buyer@example.com",
        customerPhone = "0901234567", totalAmount = 1m, unitPrice = 1m
    };

    [Fact]
    public async Task Foreign_hold_cannot_create_order()
    {
        var hold = await host.ReserveAsync();
        using var response = await host.SendAsync(HttpMethod.Post, "/api/orders", await host.CreateUserAsync("other"), Request(hold.Id));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, await host.QueryAsync(db => db.Orders.CountAsync()));
        Assert.Equal(2, (await host.InventoryAsync()).ReservedQuantity);
    }

    [Fact]
    public async Task Order_creation_requires_authentication()
    {
        using var response = await host.SendAsync(HttpMethod.Post, "/api/orders", null, Request(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, await host.QueryAsync(db => db.Orders.CountAsync()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expired_or_cancelled_hold_cannot_create_order(bool cancel)
    {
        var hold = await host.ReserveAsync();
        if (cancel)
        {
            using var cancelled = await host.SendAsync(HttpMethod.Delete, $"/api/reservations/{hold.Id}", host.OwnerToken);
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        }
        else host.Clock.Advance(ReservationApiTestHost.FixtureDuration);
        using var response = await host.SendAsync(HttpMethod.Post, "/api/orders", host.OwnerToken, Request(hold.Id));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(0, await host.QueryAsync(db => db.Orders.CountAsync()));
        Assert.Equal(0, await host.QueryAsync(db => db.OrderItems.CountAsync()));
    }

    [Theory]
    [InlineData("+84901234567")]
    [InlineData("1912345678")]
    [InlineData("091234567")]
    [InlineData("091234567890")]
    [InlineData("abc")]
    public async Task Invalid_customer_phone_returns_400(string phone)
    {
        var hold = await host.ReserveAsync();
        using var response = await host.SendAsync(
            HttpMethod.Post,
            "/api/orders",
            host.OwnerToken,
            new
            {
                reservationId = hold.Id,
                customerName = "Buyer",
                customerEmail = "buyer@example.com",
                customerPhone = phone
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await host.QueryAsync(db => db.Orders.CountAsync()));
    }

    [Fact]
    public async Task Server_uses_snapshot_and_repeated_create_cannot_duplicate_order_or_stock()
    {
        var hold = await host.ReserveAsync();
        using var first = await host.SendAsync(HttpMethod.Post, "/api/orders", host.OwnerToken, Request(hold.Id));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(500000m, (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("totalAmount").GetDecimal());
        using var duplicate = await host.SendAsync(HttpMethod.Post, "/api/orders", host.OwnerToken, Request(hold.Id));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var order = await host.QueryAsync(db => db.Orders.AsNoTracking().SingleAsync());
        Assert.Equal(500000m, order.TotalAmount);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        var item = await host.QueryAsync(db => db.OrderItems.AsNoTracking().SingleAsync());
        Assert.Equal(250000m, item.UnitPrice);
        Assert.Equal(2, item.Quantity);
        var stock = await host.InventoryAsync();
        Assert.Equal(2, stock.ReservedQuantity);
        Assert.Equal(0, stock.SoldQuantity);
    }
}
