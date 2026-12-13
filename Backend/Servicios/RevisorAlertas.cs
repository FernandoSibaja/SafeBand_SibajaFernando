using SafeBand.api.Data;

namespace SafeBand.api.Servicios;

/// <summary>
/// Cada 30 s busca pulseras que dejaron de detectarse ("Sin señal"): esa alerta no la dispara ninguna
/// lectura, al contrario, la dispara que ya no lleguen. También libera las pulseras del día que quedaron asignadas.
/// </summary>
public class RevisorAlertas(IServiceScopeFactory scopes, ILogger<RevisorAlertas> log) : BackgroundService
{
    private static readonly TimeSpan Cada = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken parar)
    {
        using var reloj = new PeriodicTimer(Cada);
        while (await reloj.WaitForNextTickAsync(parar))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
                var telegram = scope.ServiceProvider.GetRequiredService<TelegramServicio>();

                List<Models.Alerta> nuevas;
                await Alertas.Candado.WaitAsync(parar);
                try
                {
                    nuevas = await Alertas.RevisarSinSenal(db, config, DateTime.UtcNow);
                    if (nuevas.Count > 0) await db.SaveChangesAsync(parar);
                }
                finally { Alertas.Candado.Release(); }

                foreach (var alerta in nuevas)
                    await Avisos.Enviar(db, telegram, config, alerta, config["Escuela:Url"]);

                // De paso: las pulseras del día que siguen asignadas después de la salida regresan a la caja
                if (await PulserasDelDia.LiberarVencidas(db, config, DateTime.UtcNow) > 0)
                    await db.SaveChangesAsync(parar);
            }
            catch (OperationCanceledException) when (parar.IsCancellationRequested) { break; }
            catch (Exception e)
            {
                log.LogWarning("No se pudieron revisar las alertas de sin señal: {Error}", e.Message);
            }
        }
    }
}
