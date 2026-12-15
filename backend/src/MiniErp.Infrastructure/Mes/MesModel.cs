using Microsoft.EntityFrameworkCore;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Mes;
using MiniErp.Infrastructure.Auth;

namespace MiniErp.Infrastructure.Mes;

internal static class MesModel
{
    private const string Binary = "Latin1_General_100_BIN2";

    public static void Configure(ModelBuilder model)
    {
        model.Entity<ProductionOrder>(b =>
        {
            b.ToTable("ProductionOrders", "mes", t =>
            {
                t.HasCheckConstraint("CK_MesOrders_Quantity", $"[PlannedQuantity] BETWEEN 1 AND {MesRules.MaxSerials}");
                t.HasCheckConstraint("CK_MesOrders_PayloadHash", "LEN([PayloadHash])=64 AND [PayloadHash] NOT LIKE '%[^0-9A-F]%'");
                t.HasCheckConstraint("CK_MesOrders_State", """
                    ([Status]=1 AND [ReleasedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL AND [CancelledAtUtc] IS NULL AND [CancellationReason] IS NULL)
                    OR ([Status]=2 AND [ReleasedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NULL AND [CancelledAtUtc] IS NULL AND [CancellationReason] IS NULL)
                    OR ([Status]=3 AND [ReleasedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NOT NULL AND [CancelledAtUtc] IS NULL AND [CancellationReason] IS NULL)
                    OR ([Status]=4 AND [CompletedAtUtc] IS NULL AND [CancelledAtUtc] IS NOT NULL AND [CancellationReason] IS NOT NULL AND LEN([CancellationReason])>0)
                    """);
                t.HasCheckConstraint("CK_MesOrders_Time", """
                    DATEPART(TZOFFSET,[CreatedAtUtc])=0
                    AND ([ReleasedAtUtc] IS NULL OR (DATEPART(TZOFFSET,[ReleasedAtUtc])=0 AND [ReleasedAtUtc]>=[CreatedAtUtc]))
                    AND ([CompletedAtUtc] IS NULL OR (DATEPART(TZOFFSET,[CompletedAtUtc])=0 AND [CompletedAtUtc]>=[ReleasedAtUtc]))
                    AND ([CancelledAtUtc] IS NULL OR (DATEPART(TZOFFSET,[CancelledAtUtc])=0 AND [CancelledAtUtc]>=COALESCE([ReleasedAtUtc],[CreatedAtUtc])))
                    """);
            });
            b.HasIndex(x => x.RequestId).IsUnique();
            b.HasIndex(x => new { x.Status, x.Id });
            b.Property(x => x.PayloadHash).HasMaxLength(64).IsUnicode(false).UseCollation(Binary);
            b.Property(x => x.Sku).HasMaxLength(32).IsUnicode(false);
            b.Property(x => x.ProductName).HasMaxLength(160);
            b.Property(x => x.UnitName).HasMaxLength(160);
            b.Property(x => x.Note).HasMaxLength(MesRules.MaxTextLength);
            b.Property(x => x.CancellationReason).HasMaxLength(MesRules.MaxTextLength);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ErpUser>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(x => x.Serials).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            b.Navigation(x => x.Serials).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        model.Entity<ProductionSerial>(b =>
        {
            b.ToTable("Serials", "mes", t =>
            {
                t.HasCheckConstraint("CK_MesSerials_Code", "LEN([Code]) BETWEEN 1 AND 64 AND DATALENGTH([Code])=LEN([Code]) AND [Code] NOT LIKE '%[^A-Z0-9_./-]%'");
                t.HasCheckConstraint("CK_MesSerials_State", $"""
                    [Stage] BETWEEN 1 AND 4 AND [StageAttempts] BETWEEN 0 AND {MesRules.MaxAttempts}
                    AND [Sequence] BETWEEN [Stage]-1+[StageAttempts] AND ([Stage]-1)*{MesRules.MaxAttempts}+[StageAttempts]
                    AND (([Sequence]=0 AND [LastOutcome] IS NULL AND [LastOccurredAtUtc] IS NULL AND [LastRecordedAtUtc] IS NULL)
                      OR ([Sequence]>0 AND [LastOutcome] IS NOT NULL AND [LastOccurredAtUtc] IS NOT NULL AND [LastRecordedAtUtc] IS NOT NULL
                        AND DATEPART(TZOFFSET,[LastOccurredAtUtc])=0 AND DATEPART(TZOFFSET,[LastRecordedAtUtc])=0
                        AND (([LastOutcome]=1 AND [Stage]>1 AND [StageAttempts]=0) OR ([LastOutcome]=2 AND [Stage]<4 AND [StageAttempts]>0))))
                    """);
            });
            b.HasIndex(x => x.Code).IsUnique();
            b.HasIndex(x => new { x.OrderId, x.Code });
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Code).HasMaxLength(64).IsUnicode(false).UseCollation(Binary);
            b.Property(x => x.Version).IsRowVersion();
        });

        model.Entity<ProductionEvent>(b =>
        {
            b.ToTable("Events", "mes", t =>
            {
                t.HasCheckConstraint("CK_MesEvents_Station", """
                    DATALENGTH([StationCode])=LEN([StationCode])
                    AND (([Stage]=1 AND [StationCode]='ASSEMBLY-01') OR ([Stage]=2 AND [StationCode]='INSPECTION-01')
                      OR ([Stage]=3 AND [StationCode]='PACKAGING-01'))
                    """);
                t.HasCheckConstraint("CK_MesEvents_Position", $"""
                    [Outcome] IN (1,2) AND [Attempt] BETWEEN 1 AND {MesRules.MaxAttempts}
                    AND [Sequence] BETWEEN [Stage]-1+[Attempt] AND ([Stage]-1)*{MesRules.MaxAttempts}+[Attempt]
                    """);
                t.HasCheckConstraint("CK_MesEvents_Payload", "[Ingress] IN ('api','csv') AND DATALENGTH([Ingress])=3 AND LEN([PayloadHash])=64 AND [PayloadHash] NOT LIKE '%[^0-9A-F]%'");
                t.HasCheckConstraint("CK_MesEvents_Time", "DATEPART(TZOFFSET,[OccurredAtUtc])=0 AND DATEPART(TZOFFSET,[RecordedAtUtc])=0");
            });
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.StationCode).HasMaxLength(13).IsUnicode(false).UseCollation(Binary);
            b.Property(x => x.PayloadHash).HasMaxLength(64).IsUnicode(false).UseCollation(Binary);
            b.Property(x => x.Ingress).HasMaxLength(3).IsUnicode(false).UseCollation(Binary);
            b.Property(x => x.Note).HasMaxLength(MesRules.MaxTextLength);
            b.HasOne<ProductionSerial>().WithMany().HasForeignKey(x => new { x.SerialId, x.OrderId })
                .HasPrincipalKey(x => new { x.Id, x.OrderId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ErpUser>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.SerialId, x.Sequence }).IsUnique();
            b.HasIndex(x => new { x.SerialId, x.Stage, x.Attempt }).IsUnique();
            b.HasIndex(x => new { x.RecordedAtUtc, x.Id });
        });
    }
}
