using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

namespace API.Controllers;

/// <summary>
/// Endpoints tích hợp VietQR.vn (Tingo Pay) API Service:
/// - POST /vqr/api/token_generate (Basic Auth -> Bearer token)
/// - POST /vqr/bank/api/test/transaction-callback (UAT callback)
/// - POST /vqr/bank/api/transaction-callback (Production callback)
/// </summary>
[ApiController]
[AllowAnonymous]
public partial class VietQrCallbackController : ControllerBase
{
    private const int TokenExpirySeconds = 300;
    private const string VietQrScope = "vietqr_callback";

    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly IReservationService _reservationService;
    private readonly ILogger<VietQrCallbackController> _logger;

    public VietQrCallbackController(
        IConfiguration configuration,
        IHostEnvironment environment,
        IReservationService reservationService,
        ILogger<VietQrCallbackController> logger)
    {
        _configuration = configuration;
        _environment = environment;
        _reservationService = reservationService;
        _logger = logger;
    }

    [HttpPost("/vqr/api/token_generate")]
    public IActionResult GenerateToken()
    {
        var authHeader = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(authHeader) ||
            !authHeader.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return Unauthorized(new { status = "FAILED", message = "Missing Basic Authorization header." });
        }

        string decoded;
        try
        {
            var encoded = authHeader["Basic ".Length..].Trim();
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
        }
        catch
        {
            return Unauthorized(new { status = "FAILED", message = "Invalid Basic Authorization format." });
        }

        var separatorIndex = decoded.IndexOf(':');
        if (separatorIndex <= 0)
        {
            return Unauthorized(new { status = "FAILED", message = "Invalid credentials format." });
        }

        var username = decoded[..separatorIndex];
        var password = decoded[(separatorIndex + 1)..];

        var expectedUsername = Environment.GetEnvironmentVariable("VIETQR_CLIENT_USERNAME")
            ?? _configuration["VietQr:ClientUsername"]
            ?? "vindining_vqr";
        var expectedPassword = Environment.GetEnvironmentVariable("VIETQR_CLIENT_PASSWORD")
            ?? _configuration["VietQr:ClientPassword"]
            ?? "VinDiningVqr@2026";

        if (!FixedTimeEquals(username, expectedUsername) || !FixedTimeEquals(password, expectedPassword))
        {
            _logger.LogWarning("VietQR token_generate rejected invalid Basic Auth credentials for user {User}.", username);
            return Unauthorized(new { status = "FAILED", message = "Invalid username or password." });
        }

        var accessToken = CreateSignedToken(username);
        return Ok(new
        {
            access_token = accessToken,
            token_type = "Bearer",
            expires_in = TokenExpirySeconds
        });
    }

    [HttpPost("/vqr/bank/api/test/transaction-callback")]
    [HttpPost("/vqr/bank/api/transaction-callback")]
    public async Task<IActionResult> ReceiveTransactionCallbackAsync(
        [FromBody] VietQrTransactionCallbackDto payload,
        CancellationToken ct)
    {
        var authHeader = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(authHeader) ||
            !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return Unauthorized(new
            {
                error = true,
                errorReason = "INVALID_TOKEN",
                toastMessage = "Missing Bearer token.",
                @object = (object?)null
            });
        }

        var token = authHeader["Bearer ".Length..].Trim();
        if (!ValidateSignedToken(token))
        {
            return Unauthorized(new
            {
                error = true,
                errorReason = "INVALID_TOKEN",
                toastMessage = "Invalid or expired Bearer token.",
                @object = (object?)null
            });
        }

        var refTxnId = !string.IsNullOrWhiteSpace(payload.ReferenceNumber)
            ? payload.ReferenceNumber.Trim()
            : !string.IsNullOrWhiteSpace(payload.TransactionId)
                ? payload.TransactionId.Trim()
                : $"VQR-{Guid.NewGuid():N}"[..16].ToUpperInvariant();

        // Ignore outgoing/debit transactions (transType == "D")
        if (!string.IsNullOrWhiteSpace(payload.TransType) &&
            !string.Equals(payload.TransType.Trim(), "C", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("VietQR callback ignored non-credit transaction {RefTxnId} (transType={TransType}).", refTxnId, payload.TransType);
            return Ok(new
            {
                error = false,
                errorReason = "000",
                toastMessage = "Bỏ qua giao dịch ghi nợ.",
                @object = new { reftransactionid = refTxnId }
            });
        }

        var bookingCode = ExtractBookingCode(payload.OrderId, payload.Content);
        if (string.IsNullOrWhiteSpace(bookingCode))
        {
            _logger.LogInformation(
                "VietQR callback received without matching VinDining booking code. Ref={RefTxnId}, Amount={Amount}, Content={Content}",
                refTxnId, payload.Amount, payload.Content);

            return Ok(new
            {
                error = false,
                errorReason = "000",
                toastMessage = "Đã tiếp nhận giao dịch (không khớp mã đặt bàn).",
                @object = new { reftransactionid = refTxnId }
            });
        }

        try
        {
            var reservation = await _reservationService.GetReservationByCodeAsync(bookingCode, ct);
            if (payload.Amount > 0 && payload.Amount < reservation.DepositAmount)
            {
                _logger.LogWarning(
                    "VietQR callback amount mismatch for {BookingCode}: received {Received}, expected >= {Expected}.",
                    bookingCode, payload.Amount, reservation.DepositAmount);

                return Ok(new
                {
                    error = true,
                    errorReason = "INVALID_AMOUNT",
                    toastMessage = $"Số tiền chuyển ({payload.Amount:N0}) nhỏ hơn tiền cọc yêu cầu ({reservation.DepositAmount:N0}).",
                    @object = new { reftransactionid = refTxnId }
                });
            }

            await _reservationService.ConfirmDepositAsync(
                new ConfirmDepositDto(bookingCode, refTxnId, PaymentMethod.BankTransfer),
                ct);

            _logger.LogInformation(
                "VietQR callback confirmed deposit for {BookingCode} (Ref={RefTxnId}, Amount={Amount}).",
                bookingCode, refTxnId, payload.Amount);

            return Ok(new
            {
                error = false,
                errorReason = "000",
                toastMessage = "Thành công",
                @object = new { reftransactionid = refTxnId }
            });
        }
        catch (KeyNotFoundException)
        {
            _logger.LogWarning("VietQR callback booking code {BookingCode} not found (Ref={RefTxnId}).", bookingCode, refTxnId);
            return Ok(new
            {
                error = false,
                errorReason = "000",
                toastMessage = "Không tìm thấy mã đặt bàn.",
                @object = new { reftransactionid = refTxnId }
            });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "VietQR callback could not confirm {BookingCode} (Ref={RefTxnId}).", bookingCode, refTxnId);
            return Ok(new
            {
                error = false,
                errorReason = "000",
                toastMessage = ex.Message,
                @object = new { reftransactionid = refTxnId }
            });
        }
    }

    private string CreateSignedToken(string username)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ResolveSigningSecret()));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, username),
            new Claim("scope", VietQrScope)
        };

        var token = new JwtSecurityToken(
            issuer: "VinDining.VietQr",
            audience: "VietQrCallback",
            claims: claims,
            expires: DateTime.UtcNow.AddSeconds(TokenExpirySeconds),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private bool ValidateSignedToken(string token)
    {
        var handler = new JwtSecurityTokenHandler();
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "VinDining.VietQr",
            ValidateAudience = true,
            ValidAudience = "VietQrCallback",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ResolveSigningSecret())),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(10)
        };

        try
        {
            var principal = handler.ValidateToken(token, validationParameters, out _);
            return string.Equals(principal.FindFirst("scope")?.Value, VietQrScope, StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private string ResolveSigningSecret() =>
        Environment.GetEnvironmentVariable("VIETQR_TOKEN_SECRET")
        ?? JwtTokenService.ResolveSecret(_configuration, _environment);

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return leftBytes.Length == rightBytes.Length &&
               CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private static string? ExtractBookingCode(string? orderId, string? content)
    {
        var match = TryMatchBookingCode(orderId) ?? TryMatchBookingCode(content);
        return match;
    }

    private static string? TryMatchBookingCode(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
            return null;

        var m = BookingCodeRegex().Match(source.ToUpperInvariant());
        if (!m.Success)
            return null;

        // Normalize both "VD261215AB12C" and "VD-261215-AB12C" to "VD-261215-AB12C"
        return $"VD-{m.Groups[1].Value}-{m.Groups[2].Value}";
    }

    [GeneratedRegex(@"VD-?(\d{6})-?([A-Z0-9]{5})", RegexOptions.CultureInvariant)]
    private static partial Regex BookingCodeRegex();
}

public sealed class VietQrTransactionCallbackDto
{
    [JsonPropertyName("transactionid")]
    public string? TransactionId { get; set; }

    [JsonPropertyName("transactiontime")]
    public long? TransactionTime { get; set; }

    [JsonPropertyName("referencenumber")]
    public string? ReferenceNumber { get; set; }

    [JsonPropertyName("amount")]
    public decimal Amount { get; set; }

    [JsonPropertyName("content")]
    public string? Content { get; set; }

    [JsonPropertyName("bankaccount")]
    public string? BankAccount { get; set; }

    [JsonPropertyName("transType")]
    public string? TransType { get; set; }

    [JsonPropertyName("orderId")]
    public string? OrderId { get; set; }

    [JsonPropertyName("terminalCode")]
    public string? TerminalCode { get; set; }

    [JsonPropertyName("subTerminalCode")]
    public string? SubTerminalCode { get; set; }

    [JsonPropertyName("serviceCode")]
    public string? ServiceCode { get; set; }

    [JsonPropertyName("sign")]
    public string? Sign { get; set; }
}
