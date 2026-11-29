using Microsoft.EntityFrameworkCore;
using MiniErp.Domain.Assistant;
using MiniErp.Infrastructure.Auth;

namespace MiniErp.Infrastructure.Assistant;

internal static class AssistantModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<AssistantConversation>(c =>
        {
            c.ToTable("Conversations", "assistant", table => table.HasCheckConstraint("CK_AssistantConversations_Mode",
                "[Mode] IN ('knowledge','business','inventory')"));
            c.HasKey(x => x.Id);
            c.HasOne<ErpUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            c.HasIndex(x => new { x.OwnerId, x.CreatedAtUtc, x.Id });
            c.Property(x => x.Mode).HasMaxLength(12).IsUnicode(false);
            c.Property(x => x.Title).HasMaxLength(100);
        });
        model.Entity<AssistantTurn>(t =>
        {
            t.ToTable("Turns", "assistant", table =>
            {
                table.HasCheckConstraint("CK_AssistantTurns_Status", "[Status] BETWEEN 1 AND 6 AND (([Status] IN (1,2) AND [CompletedAtUtc] IS NULL) OR ([Status] IN (3,4,5,6) AND [CompletedAtUtc] IS NOT NULL)) AND ([Status]<>2 OR [AttemptedAtUtc] IS NOT NULL)");
                table.HasCheckConstraint("CK_AssistantTurns_Cost", "[ReservedCostUsd]>=0 AND ([ActualCostUsd] IS NULL OR [ActualCostUsd]>=0)");
                table.HasCheckConstraint("CK_AssistantTurns_Vote", "[Vote] IS NULL OR ([Status]=3 AND [Vote] IN (-1,1))");
            });
            t.HasKey(x => x.Id);
            t.HasOne(x => x.Conversation).WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
            t.HasIndex(x => new { x.ConversationId, x.RequestId }).IsUnique();
            t.HasIndex(x => new { x.ConversationId, x.CreatedAtUtc, x.Id });
            t.HasIndex(x => new { x.ConversationId, x.Status, x.DeadlineUtc });
            t.HasIndex(x => x.AttemptedAtUtc);
            t.Property(x => x.Question).HasMaxLength(1000);
            t.Property(x => x.Answer).HasMaxLength(3000);
            t.Property(x => x.PayloadHash).HasMaxLength(64).IsUnicode(false).IsFixedLength();
            t.Property(x => x.RequiredGrantsJson).HasMaxLength(1600);
            t.Property(x => x.EvidenceJson).HasMaxLength(24_576);
            t.Property(x => x.CitationIdsJson).HasMaxLength(2000);
            t.Property(x => x.Outcome).HasMaxLength(40).IsUnicode(false);
            t.Property(x => x.ReservedCostUsd).HasPrecision(24, 8);
            t.Property(x => x.ActualCostUsd).HasPrecision(24, 8);
        });
    }
}
