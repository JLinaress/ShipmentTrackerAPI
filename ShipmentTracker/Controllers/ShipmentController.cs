using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ShipmentTracker.Data;
using ShipmentTracker.DTOs.ShipmentDTOs;
using ShipmentTracker.Models;

namespace ShipmentTracker.Controllers;

[ApiController]
[Route("shipments")]
public class ShipmentController(ShipmentDbContext db) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ShipmentResponse>> Create(
        CreateShipmentRequest request,
        CancellationToken cancellationToken)
    {
        var reference = request.Reference.Trim();

        if (string.IsNullOrEmpty(reference))
        {
            return BadRequest(new
            {
                message = "Reference cannot be blank."
            });
        }
        
        var now = DateTime.UtcNow;
        
        var shipment = new Shipment
        {
            Reference = reference,
            CreatedAt = now,
            UpdatedAt = now
        };
        
        db.Shipments.Add(shipment);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            })
        {
            return Conflict(new
            {
                message = "A shipment with the same reference already exists."
            });
        }
        
        return CreatedAtAction(
            nameof(GetById),
            new { id = shipment.Id },
            ToResponse(shipment));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ShipmentResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var shipment = await db.Shipments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);

        if (shipment is null)
        {
            return NotFound();
        }
        
        return Ok(ToResponse(shipment));
    }

    [HttpPatch("{id:guid}/status")]
    public async Task<ActionResult<ShipmentResponse>> UpdateStatus(
        Guid id,
        UpdateShipmentStatusRequest request,
        CancellationToken cancellationToken)
    {
        var shipment = await db.Shipments
            .SingleOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);

        if (shipment is null)
        {
            return NotFound();
        }
        
        var nextStatus = request.Status!.Value;

        if (!ShipmentStatusRules.CanTransition(
                shipment.Status,
                nextStatus))
        {
            return Conflict(new
            {
                message = $"Status cannot change {shipment.Status} to {nextStatus}."
            });
        }
        
        var now = DateTime.UtcNow;

        db.ShipmentStatusHistory.Add(new ShipmentStatusHistory
        {
            ShipmentId = shipment.Id,
            PreviousStatus = shipment.Status,
            NewStatus = nextStatus,
            ChangeStatusUtc = now
        });
        
        shipment.Status = nextStatus;
        shipment.UpdatedAt = now;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return Conflict(new
            {
                message = "The shipment status was updated by another request. Read it again."
            });
        }
        
        return Ok(ToResponse(shipment));
    }

    public async Task<ActionResult> GetHistory(
        Guid id,
        CancellationToken cancellationToken)
    {
        var shipmentExists = await db.Shipments
            .AnyAsync(x => x.Id == id,
                cancellationToken);

        if (!shipmentExists)
        {
            return NotFound();
        }

        var history = await db.ShipmentStatusHistory
            .AsNoTracking()
            .Where(x => x.ShipmentId == id)
            .OrderBy(x => x.ChangeStatusUtc)
            .Select(x => new
            {
                x.Id,
                x.PreviousStatus,
                x.NewStatus,
                x.ChangeStatusUtc
            })
            .ToListAsync(cancellationToken);
        
        return Ok(history);
    }

    static ShipmentResponse ToResponse(Shipment shipment) =>
        new ShipmentResponse(
            shipment.Id,
            shipment.Reference,
            shipment.Status,
            shipment.CreatedAt,
            shipment.UpdatedAt);
}