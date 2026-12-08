using Bakery.Api.Contracts;
using Bakery.Core.Orders;
using Bakery.Core.Payments;
using Bakery.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Controllers;

[ApiController]
[Route("api/orders")]
public class OrdersController(CheckoutService checkout, BakeryDbContext db, TimeProvider clock) : ControllerBase
{
    /// <summary>Prices a cart without saving anything: the "review your order" step.</summary>
    [HttpPost("quote")]
    public async Task<QuoteResponse> Quote(CartRequest request, CancellationToken ct) =>
        QuoteResponse.From(await checkout.QuoteAsync(request.ToCart(), ct));

    /// <summary>Prices the cart and saves it as an order.</summary>
    [HttpPost]
    public async Task<ActionResult<OrderResponse>> Place(CartRequest request, CancellationToken ct)
    {
        var quote = await checkout.QuoteAsync(request.ToCart(), ct);
        var order = Order.FromQuote(quote, clock.GetUtcNow());

        db.Orders.Add(order); // EF saves the order and all its lines together
        await db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = order.Id }, OrderResponse.From(order));
    }

    /// <summary>
    /// Takes a cash payment: asks the Coin service for the change breakdown, then
    /// marks the order paid. The order is only saved if the Coin call succeeds.
    /// </summary>
    [HttpPost("{id:int}/payments")]
    public async Task<ActionResult<PaymentResponse>> Pay(int id, PaymentRequest request, [FromServices] IChangeService changeService, CancellationToken ct)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return NotFound();
        if (order.IsPaid) throw new OrderAlreadyPaidException(order.Id);

        var change = await changeService.GetChangeAsync(order.Total, request.AmountTendered, ct);

        order.MarkPaid(request.AmountTendered, change.Change, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);

        return new PaymentResponse(order.Id, order.Total, request.AmountTendered, change.Change,
            change.Items.Select(i => new ChangeItemResponse(i.Denomination, i.Count)).ToList());
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderResponse>> GetById(int id, CancellationToken ct)
    {
        var order = await db.Orders
            .AsNoTracking()
            .Include(o => o.Lines) // load the lines in the same query (a SQL JOIN)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        return order is null ? NotFound() : OrderResponse.From(order);
    }
}
