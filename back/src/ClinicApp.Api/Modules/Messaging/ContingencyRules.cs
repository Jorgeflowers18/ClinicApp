using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Si un canal no puede entregar un aviso, a cuál pasar (MSG-03, W7). Tabla <c>message_contingency_rules</c>, sin
/// CRUD: la llena la migración (MSG-00, A8).
/// </summary>
public class MessageContingencyRule
{
    public Guid Id { get; set; }
    public string PrimaryChannel { get; set; } = "";
    public string FallbackChannel { get; set; } = "";

    /// <summary>En qué caso se aplica (<see cref="ContingencyTriggers"/>).</summary>
    public string Trigger { get; set; } = "";

    /// <summary>Para qué tipo de mensaje; <c>null</c> = todos los avisos de citas.</summary>
    public string? MessageType { get; set; }

    public string Description { get; set; } = "";
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}

public static class ContingencyTriggers
{
    /// <summary>WhatsApp falló del todo: error definitivo, intentos agotados o "failed" en el webhook.</summary>
    public const string FalloEnvio = "fallo_envio";

    /// <summary>El paciente no tiene un celular válido (<see cref="PhoneNumbers"/>).</summary>
    public const string SinDestinatario = "sin_destinatario";

    /// <summary>La plantilla de WhatsApp del tipo está inactiva, sin aprobar, rechazada, pausada o no coincide.</summary>
    public const string PlantillaNoDisponible = "plantilla_no_disponible";

    public static readonly string[] All = [FalloEnvio, SinDestinatario, PlantillaNoDisponible];
}

public static class ContingencyRuleSeed
{
    public static readonly Guid FalloEnvio = Guid.Parse("00000000-0000-7000-8000-0000000000c1");
    public static readonly Guid SinDestinatario = Guid.Parse("00000000-0000-7000-8000-0000000000c2");
    public static readonly Guid PlantillaNoDisponible = Guid.Parse("00000000-0000-7000-8000-0000000000c3");

    private static readonly DateTime CreatedAt = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);

    public static readonly MessageContingencyRule[] Rules =
    [
        Rule(FalloEnvio, ContingencyTriggers.FalloEnvio, "Si WhatsApp no entrega el mensaje, se envía por correo."),
        Rule(SinDestinatario, ContingencyTriggers.SinDestinatario, "Si el paciente no tiene un celular válido, se envía por correo."),
        Rule(PlantillaNoDisponible, ContingencyTriggers.PlantillaNoDisponible, "Si la plantilla de WhatsApp no está aprobada y activa, se envía por correo."),
    ];

    private static MessageContingencyRule Rule(Guid id, string trigger, string description) => new()
    {
        Id = id, PrimaryChannel = MessageChannels.WhatsApp, FallbackChannel = MessageChannels.Email, Trigger = trigger,
        MessageType = null, Description = description, Active = true, CreatedAt = CreatedAt,
    };
}

public class MessageContingencyRuleConfiguration : IEntityTypeConfiguration<MessageContingencyRule>
{
    private static string InList(IEnumerable<string> values) => string.Join(", ", values.Select(value => $"'{value}'"));

    public void Configure(EntityTypeBuilder<MessageContingencyRule> builder)
    {
        builder.ToTable("message_contingency_rules", table =>
        {
            table.HasCheckConstraint("ck_message_contingency_rules_channels", "primary_channel <> fallback_channel");
            table.HasCheckConstraint("ck_message_contingency_rules_trigger", $"trigger IN ({InList(ContingencyTriggers.All)})");
            table.HasCheckConstraint("ck_message_contingency_rules_type", $"message_type IN ({InList(MessageTypes.All)})");
        });
        builder.Property(rule => rule.PrimaryChannel).HasMaxLength(10);
        builder.Property(rule => rule.FallbackChannel).HasMaxLength(10);
        builder.Property(rule => rule.Trigger).HasMaxLength(25);
        builder.Property(rule => rule.MessageType).HasMaxLength(25);
        builder.Property(rule => rule.Description).HasMaxLength(200);

        builder.HasOne<MessageChannel>().WithMany().HasForeignKey(rule => rule.PrimaryChannel).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MessageChannel>().WithMany().HasForeignKey(rule => rule.FallbackChannel).OnDelete(DeleteBehavior.Restrict);

        // Una sola regla por caso; "todos los tipos" (null) cuenta como un valor más.
        builder.HasIndex(rule => new { rule.PrimaryChannel, rule.Trigger, rule.MessageType }).IsUnique().AreNullsDistinct(false);

        builder.HasData(ContingencyRuleSeed.Rules);
    }
}
