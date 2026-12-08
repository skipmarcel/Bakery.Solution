using Bakery.Api.Contracts;
using Bakery.Core.Orders;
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
