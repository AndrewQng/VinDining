using Microsoft.AspNetCore.Authorization;

namespace API.Controllers;

[Route("api/tables")]
[Authorize]
public class TableController : ApiControllerBase
{
    private readonly ITableService _tableService;
    private readonly IOrderService _orderService;
    private readonly IReservationService _reservationService;
    private readonly IAuthorizationService _authorizationService;

    public TableController(
        ITableService tableService,
        IOrderService orderService,
        IReservationService reservationService,
        IAuthorizationService authorizationService)
    {
        _tableService = tableService;
        _orderService = orderService;
        _reservationService = reservationService;
        _authorizationService = authorizationService;
    }

    [HttpPost("{id}/check-in")]
    [Authorize(Policy = "Permission:table.checkin")]
    public async Task<IActionResult> CheckInReservationAsync(Guid id, [FromBody] CheckInDto dto, CancellationToken ct)
    {
        var result = await _tableService.CheckInReservationAsync(id, dto, ct);
        var table = await _tableService.GetTableByIdAsync(id, ct);
        var order = await _orderService.GetActiveOrderByTableAsync(id, ct);
        if (order == null && !string.IsNullOrWhiteSpace(table.CurrentReservationCode))
        {
            try
            {
                var res = await _reservationService.GetReservationByCodeAsync(table.CurrentReservationCode!, ct);
                if (res.TableId != id)
                {
                    order = await _orderService.GetActiveOrderByTableAsync(res.TableId, ct);
                }
            }
            catch
            {
                // Ignore if reservation code is synthetic or not found
            }
        }
        return Ok(new
        {
            success = result,
            message = "Check-in nhận bàn thành công.",
            table,
            order
        });
    }

    [HttpPost("{id}/walk-in")]
    [Authorize(Policy = "Permission:table.checkin")]
    public async Task<IActionResult> CheckInWalkInAsync(Guid id, [FromBody] WalkInDto dto, CancellationToken ct)
    {
        var result = await _tableService.CheckInWalkInAsync(id, dto, ct);
        var table = await _tableService.GetTableByIdAsync(id, ct);
        return Ok(new
        {
            success = true,
            tableId = result,
            message = "Mở bàn trực tiếp cho thực khách thành công.",
            id = table.Id,
            tableNumber = table.TableNumber,
            qrCode = table.QrCode,
            capacity = table.Capacity,
            zone = table.Zone,
            status = table.Status,
            posX = table.PosX,
            posY = table.PosY,
            isActive = table.IsActive,
            assignedStaffId = table.AssignedStaffId,
            assignedStaffName = table.AssignedStaffName,
            currentOrderId = table.CurrentOrderId,
            currentReservationCode = table.CurrentReservationCode,
            guestCount = dto.GuestCount ?? dto.PartySize,
            holdExpiresAt = table.HoldExpiresAt,
            checkoutRequestedAt = table.CheckoutRequestedAt
        });
    }

    [HttpPost("{sourceId}/transfer")]
    [Authorize(Policy = "Permission:table.transfer")]
    public async Task<IActionResult> TransferTableAsync(Guid sourceId, [FromBody] TransferTableDto dto, CancellationToken ct)
    {
        var result = await _tableService.TransferTableAsync(sourceId, dto, ct);
        var sourceTable = await _tableService.GetTableByIdAsync(sourceId, ct);
        var targetTable = await _tableService.GetTableByIdAsync(dto.TargetTableId, ct);
        return Ok(new
        {
            success = result,
            message = "Điều chuyển bàn thành công.",
            sourceTable,
            targetTable
        });
    }

    [HttpPost("merge")]
    [Authorize(Policy = "Permission:table.merge")]
    public async Task<IActionResult> MergeTablesAsync([FromBody] MergeTablesDto dto, CancellationToken ct)
    {
        var result = await _tableService.MergeTablesAsync(dto, ct);
        return Ok(new { success = result, message = "Gộp bàn thành công." });
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetFloorPlanAsync(CancellationToken ct)
    {
        var result = await _tableService.GetFloorPlanAsync(ct);
        var canReadReservation = await HasPermissionAsync("Permission:reservation.read");
        var canReadOrder = await HasPermissionAsync("Permission:order.read");
        return Ok(result.Select(table => RedactPublicTable(table, canReadReservation, canReadOrder)));
    }

    [HttpGet("{id}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetTableByIdAsync(Guid id, CancellationToken ct)
    {
        var table = await _tableService.GetTableByIdAsync(id, ct);
        var canReadReservation = await HasPermissionAsync("Permission:reservation.read");
        var canReadOrder = await HasPermissionAsync("Permission:order.read");
        var activeOrder = canReadOrder
            ? await _orderService.GetActiveOrderByTableAsync(id, ct)
            : null;
        ReservationDetailDto? activeReservation = null;
        if (canReadReservation && !string.IsNullOrWhiteSpace(table.CurrentReservationCode))
        {
            try
            {
                activeReservation = await _reservationService.GetReservationByCodeAsync(table.CurrentReservationCode!, ct);
                if (canReadOrder && activeOrder == null && activeReservation.TableId != id)
                {
                    activeOrder = await _orderService.GetActiveOrderByTableAsync(activeReservation.TableId, ct);
                }
            }
            catch
            {
                // Ignore if reservation code is synthetic or not found
            }
        }

        var publicTable = RedactPublicTable(table, canReadReservation, canReadOrder);
        return Ok(new
        {
            id = table.Id,
            tableNumber = table.TableNumber,
            qrCode = table.QrCode,
            capacity = table.Capacity,
            zone = table.Zone,
            status = table.Status,
            posX = table.PosX,
            posY = table.PosY,
            currentOrderId = publicTable.CurrentOrderId,
            isActive = table.IsActive,
            assignedStaffId = publicTable.AssignedStaffId,
            assignedStaffName = publicTable.AssignedStaffName,
            currentReservationCode = publicTable.CurrentReservationCode,
            guestCount = publicTable.GuestCount,
            holdExpiresAt = publicTable.HoldExpiresAt,
            checkoutRequestedAt = canReadOrder ? table.CheckoutRequestedAt : null,
            table = publicTable,
            activeOrder,
            activeReservation
        });
    }

    private async Task<bool> HasPermissionAsync(string policy)
        => (await _authorizationService.AuthorizeAsync(User, policy)).Succeeded;

    private static TableDto RedactPublicTable(TableDto table, bool canReadReservation, bool canReadOrder)
        => table with
        {
            CurrentOrderId = canReadOrder ? table.CurrentOrderId : null,
            AssignedStaffId = canReadOrder ? table.AssignedStaffId : null,
            AssignedStaffName = canReadOrder ? table.AssignedStaffName : null,
            CurrentReservationCode = canReadReservation ? table.CurrentReservationCode : null,
            HoldExpiresAt = canReadReservation ? table.HoldExpiresAt : null,
            GuestCount = canReadReservation ? table.GuestCount : null,
            CheckoutRequestedAt = canReadOrder ? table.CheckoutRequestedAt : null
        };

    [HttpPatch("{id}/status")]
    [Authorize(Policy = "Permission:table.status")]
    public async Task<IActionResult> UpdateTableStatusAsync(Guid id, [FromBody] UpdateTableStatusDto dto, CancellationToken ct)
    {
        var result = await _tableService.UpdateTableStatusAsync(id, dto, ct);
        var table = await _tableService.GetTableByIdAsync(id, ct);
        return Ok(new
        {
            success = result,
            message = "Cập nhật trạng thái bàn thành công.",
            id = table.Id,
            tableNumber = table.TableNumber,
            qrCode = table.QrCode,
            capacity = table.Capacity,
            zone = table.Zone,
            status = table.Status,
            posX = table.PosX,
            posY = table.PosY,
            isActive = table.IsActive,
            assignedStaffId = table.AssignedStaffId,
            assignedStaffName = table.AssignedStaffName,
            currentOrderId = table.CurrentOrderId,
            currentReservationCode = table.CurrentReservationCode,
            guestCount = table.GuestCount,
            holdExpiresAt = table.HoldExpiresAt,
            checkoutRequestedAt = table.CheckoutRequestedAt
        });
    }
}
