using Doruk.Application.Kasa;
using Doruk.Application.Ortak;
using Doruk.Domain.Ortak;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Doruk.Api.Hosting;

/// <summary>
/// Bilinen hataları RFC 7807 problem yanıtına çevirir. Beklenmeyen hatalarda ayrıntı (yığın, SQL, bağlantı bilgisi)
/// istemciye dönmez; yalnızca korelasyon kimliğiyle loglanır.
/// </summary>
internal sealed partial class DorukExceptionHandler(IProblemDetailsService problemDetails, ILogger<DorukExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, baslik, detay) = exception switch
        {
            DomainException e => (StatusCodes.Status400BadRequest, "Geçersiz istek", e.Message),
            NotFoundException e => (StatusCodes.Status404NotFound, "Bulunamadı", e.Message),
            ForbiddenException e => (StatusCodes.Status403Forbidden, "Yetkisiz işlem", e.Message),
            ConflictException e => (StatusCodes.Status409Conflict, "Çakışma", e.Message),
            CokSikIstekException e => (StatusCodes.Status429TooManyRequests, "Çok sık istek", e.Message),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Çakışma",
                "Kayıt siz görüntüledikten sonra değiştirilmiş. Sayfayı yenileyip tekrar deneyin."),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                (StatusCodes.Status409Conflict, "Çakışma", "Aynı bilgilerle kayıtlı bir kayıt zaten var."),
            GizliVeriException e => (StatusCodes.Status503ServiceUnavailable, "Anahtar kasası hatası", e.Message),
            BadHttpRequestException e => (e.StatusCode, "Geçersiz istek", "İstek gövdesi okunamadı."),
            _ => (0, string.Empty, string.Empty),
        };

        if (status == 0)
        {
            return false;
        }

        var tur = exception.GetType();
        LogBilinenHata(logger, status, tur);
        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = { Status = status, Title = baslik, Detail = detay },
        }).ConfigureAwait(false);
    }

    // İstisnanın kendisi loglanmaz: PostgreSQL benzersizlik hatasının ayrıntısı anahtar değerlerini
    // (ör. TCKN olabilen vergi numarası) içerir. Yalnızca durum kodu ve hata türü yazılır.
    [LoggerMessage(Level = LogLevel.Information, Message = "İstek {Durum} ile sonuçlandı: {HataTuru}")]
    private static partial void LogBilinenHata(ILogger logger, int durum, Type hataTuru);
}
