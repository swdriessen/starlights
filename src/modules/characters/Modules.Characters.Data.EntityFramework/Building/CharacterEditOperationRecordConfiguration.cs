using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building;

internal sealed class CharacterEditOperationRecordConfiguration : IEntityTypeConfiguration<CharacterEditOperationRecord>
{
    public void Configure(EntityTypeBuilder<CharacterEditOperationRecord> builder)
    {
        builder.ToTable("character_edit_operations", table =>
        {
            table.UseSqlOutputClause(false);
            table.HasCheckConstraint("CK_character_edit_operations_fingerprint_version",
                "[fingerprint_version] IN (1, 2, 3)");
            table.HasCheckConstraint("CK_character_edit_operations_owner",
                "([fingerprint_version] IN (1, 2) AND [owner_id_at_acceptance] IS NULL) OR ([fingerprint_version] = 3 AND [owner_id_at_acceptance] IS NOT NULL)");
            table.HasCheckConstraint("CK_character_edit_operations_lifecycle",
                """
                (
                    [lifecycle_state] = 'Accepted'
                    AND [revision] IS NOT NULL
                    AND [status] IS NOT NULL
                    AND [status] IN ('pending', 'ready', 'failed')
                    AND (
                        (
                            [fingerprint_version] = 1
                            AND [operation_origin] = 'unknown'
                            AND [operation_kind] IS NULL
                            AND [expected_revision] IS NULL
                            AND [capability_payload] IS NULL
                            AND [capability_payload_digest] IS NULL
                        )
                        OR
                        (
                            [fingerprint_version] = 2
                            AND [operation_origin] IN ('unknown', 'direct', 'preview')
                            AND [operation_kind] IS NOT NULL
                            AND [expected_revision] IS NOT NULL
                            AND [expected_revision] >= 0
                            AND [revision] = [expected_revision] + 1
                            AND (
                                ([capability_payload] IS NULL AND [capability_payload_digest] IS NULL)
                                OR ([capability_payload] IS NOT NULL AND [capability_payload_digest] IS NOT NULL)
                            )
                        )
                        OR
                        (
                            [fingerprint_version] = 3
                            AND [operation_origin] = 'preview'
                            AND [operation_kind] = 'character-content-migration:us04-v1'
                            AND [owner_id_at_acceptance] IS NOT NULL
                            AND [expected_revision] IS NOT NULL
                            AND [expected_revision] >= 0
                            AND [revision] = [expected_revision] + 1
                            AND [capability_payload] IS NOT NULL
                            AND [capability_payload_digest] IS NOT NULL
                        )
                    )
                )
                OR
                (
                    [lifecycle_state] IN ('PreviewReady', 'PreviewStale', 'PreviewCancelled')
                    AND [fingerprint_version] = 2
                    AND [operation_origin] IN ('unknown', 'preview')
                    AND [operation_kind] IS NOT NULL
                    AND [expected_revision] IS NOT NULL
                    AND [expected_revision] >= 0
                    AND [revision] IS NULL
                    AND [status] IS NULL
                    AND [capability_payload] IS NOT NULL
                    AND [capability_payload_digest] IS NOT NULL
                )
                """);
        });
        builder.HasKey(record => new { record.CharacterId, record.OperationId });
        builder.Property(record => record.CharacterId).HasColumnName("character_id")
            .HasConversion(id => id.Value, value => new CharacterId(value));
        builder.HasOne<CharacterBuildRecord>().WithMany().HasForeignKey(record => record.CharacterId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(record => record.OperationId).HasColumnName("operation_id").ValueGeneratedNever();
        builder.Property(record => record.Revision).HasColumnName("revision");
        builder.Property(record => record.Fingerprint).HasColumnName("fingerprint").HasMaxLength(64);
        builder.Property(record => record.FingerprintVersion).HasColumnName("fingerprint_version").HasDefaultValue(1);
        builder.Property(record => record.OperationOrigin).HasColumnName("operation_origin").HasMaxLength(20)
            .HasDefaultValue(CharacterEditOperationOrigins.Unknown);
        builder.Property(record => record.OperationKind).HasColumnName("operation_kind").HasMaxLength(100);
        builder.Property(record => record.ExpectedRevision).HasColumnName("expected_revision");
        builder.Property(record => record.LifecycleState).HasColumnName("lifecycle_state").HasMaxLength(32)
            .HasDefaultValue(CharacterEditOperationLifecycle.Accepted);
        builder.Property(record => record.Status).HasColumnName("status").HasMaxLength(20);
        builder.Property(record => record.CapabilityPayload).HasColumnName("capability_payload");
        builder.Property(record => record.CapabilityPayloadDigest).HasColumnName("capability_payload_digest").HasMaxLength(64);
        builder.Property(record => record.RetainedAsEvidence).HasColumnName("retained_as_evidence").HasDefaultValue(false);
        builder.Property(record => record.Failure).HasColumnName("failure").HasMaxLength(200);
        builder.Property(record => record.Sheet).HasColumnName("sheet");
        builder.Property(record => record.OwnerIdAtAcceptance).HasColumnName("owner_id_at_acceptance");
        builder.HasIndex(record => record.Status);
        builder.HasIndex(record => new { record.CharacterId, record.Revision }).IsUnique()
            .HasFilter("[revision] IS NOT NULL");
    }
}
