using System.Data.Common;
using Doruk.Application.Ortak;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Doruk.Infrastructure.Persistence;

/// <summary>
/// Her bağlantı açılışında PostgreSQL oturum değişkenlerini atar. RLS politikaları bu değerleri okur.
/// Havuzdan gelen bağlantıda önceki isteğin değeri kalmasın diye kiracı yoksa da boş değer yazılır.
/// </summary>
internal sealed class TenantConnectionInterceptor(ITenantContext tenant) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(connection);
        using var cmd = Hazirla(connection);
        cmd.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var cmd = Hazirla(connection);
        await using (cmd.ConfigureAwait(false))
        {
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private DbCommand Hazirla(DbConnection connection)
    {
        var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT set_config('app.tenant_id', @tenant, false),
                   set_config('app.super_admin', @super, false),
                   set_config('app.kimlik_islemi', @kimlik, false)
            """;
        var p1 = cmd.CreateParameter();
        p1.ParameterName = "tenant";
        p1.Value = tenant.TenantId?.ToString() ?? string.Empty;
        cmd.Parameters.Add(p1);
        var p2 = cmd.CreateParameter();
        p2.ParameterName = "super";
        p2.Value = tenant.SuperYonetici ? "on" : "off";
        cmd.Parameters.Add(p2);
        var p3 = cmd.CreateParameter();
        p3.ParameterName = "kimlik";
        p3.Value = tenant.KimlikIslemi ? "on" : "off";
        cmd.Parameters.Add(p3);
        return cmd;
    }
}
