using System.Net;
using System.Net.Http.Json;
using EventGO.Application.Payments;
using EventGO.Infrastructure.Payments;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EventGO.Tests;

public sealed class SqlServerPaymentCallbackTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Repeated_or_concurrent_http_callbacks_complete_and_issue_tickets_once(bool concurrent)
    {
        await using var database = await SqlServerProcedureTestDatabase.CreateAsync(SqlReservationFixture.Server());
        var payable = await SqlReservationFixture.PayableAsync(database);
        await using var config = database.CreateContext();
        // Already isolated by the SQL fixture; no application database/config is read.
        await using var basis = new AuthApiFactory(config.Database.GetConnectionString());
        const string fixtureSecret = "test-only-callback-interoperability-key";
        await using var factory = basis.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("PaymentGate:Secret", fixtureSecret);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new TestTimeProvider(database.Now));
            });
        });
        using var client = factory.CreateClient();
        var payload = new PaymentGateWebhookRequest
        {
            BuildId = payable.PaymentReference, BookingId = payable.OrderCode,
            Amount = 1000000m, Status = "SUCCESS", Timestamp = database.Now.ToUnixTimeSeconds()
        };
        var signature = PaymentGateSignatures.SignWebhook(payload.BuildId, payload.BookingId,
            1000000, payload.Status, payload.Timestamp, fixtureSecret);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task CallbackAsync()
        {
            await gate.Task;
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/callback");
            request.Headers.Add("X-Signature", signature);
            request.Content = JsonContent.Create(payload);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("SUCCESS", (await response.Content.ReadFromJsonAsync<PaymentStatusResponse>())!.Status);
        }
        if (concurrent)
        {
            var callbacks = Enumerable.Range(0, 4).Select(_ => CallbackAsync()).ToArray();
            gate.SetResult();
            await Task.WhenAll(callbacks).WaitAsync(TimeSpan.FromSeconds(30));
        }
        else
        {
            gate.SetResult();
            for (var i = 0; i < 4; i++) await CallbackAsync();
        }
        await SqlReservationFixture.AssertFinalAsync(database, payable, paid: true);
        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Orders.CountAsync());
        var payment = Assert.Single(await verify.Payments.AsNoTracking().ToListAsync());
        Assert.Equal(1000000m, payment.Amount);
        Assert.Equal(payable.PaymentReference, payment.ProviderTransactionId);
    }
}
