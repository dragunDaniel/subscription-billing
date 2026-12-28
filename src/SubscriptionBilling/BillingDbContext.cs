using Microsoft.EntityFrameworkCore;

namespace SubscriptionBilling;

public class BillingDbContext(DbContextOptions<BillingDbContext> options) : DbContext(options)
{
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<Charge> Charges => Set<Charge>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Subscription>(subscription =>
        {
            subscription.Property(s => s.Id).ValueGeneratedNever();
            subscription.Property(s => s.Customer).HasMaxLength(100);
            subscription.Property(s => s.Currency).HasMaxLength(3).IsUnicode(false).IsFixedLength();
            subscription.Property(s => s.CardToken).HasMaxLength(64).IsUnicode(false);
            subscription.Property(s => s.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
            subscription.HasIndex(s => new { s.Status, s.NextAttemptOn });
            subscription.HasMany(s => s.Charges).WithOne().HasForeignKey(c => c.SubscriptionId);
            subscription.Ignore(s => s.NextCharge);
        });

        modelBuilder.Entity<Charge>(charge =>
        {
            // One result per try: if a message is processed twice at once, only one of them can be saved.
            charge.HasKey(c => new { c.SubscriptionId, c.Period, c.Attempt });
            charge.Property(c => c.Result).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        });
    }
}
