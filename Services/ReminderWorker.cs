/// <summary>Background job: every 30 minutes, refreshes overdue statuses and sends due/overdue reminders.</summary>
public class ReminderWorker(PaymentService payments, ILogger<ReminderWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
        do
        {
            try { payments.RunChecks(); }
            catch (Exception e) { log.LogWarning(e, "Reminder check failed; will retry in 30 minutes."); }
        } while (await timer.WaitForNextTickAsync(stop));
    }
}
