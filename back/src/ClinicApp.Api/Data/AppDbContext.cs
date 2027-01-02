using ClinicApp.Api.Common;
using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.ClinicalHistory;
using ClinicApp.Api.Modules.Finance;
using ClinicApp.Api.Modules.Institution;
using ClinicApp.Api.Modules.Inventory;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Patients;
using ClinicApp.Api.Modules.Staff;
using ClinicApp.Api.Modules.Treatments;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Data;

/// <summary>
/// Representa la base de datos dentro del código. Cada DbSet es una tabla:
/// con él se consulta (LINQ) y se guardan cambios (SaveChangesAsync).
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options, TenantContext? tenant = null) : DbContext(options)
{
    /// <summary>
    /// La clínica de la sesión (MC-01): la usan los filtros globales de <see cref="TenantQueryFilters"/>. Sin
    /// <see cref="TenantContext"/> (las herramientas de EF), ninguna.
    /// </summary>
    public Guid CurrentInstitutionId => tenant?.InstitutionId ?? Guid.Empty;

    /// <summary>MC-03: con alcance <c>sedes</c>, lo que es de una sede se limita a <see cref="CurrentBranchIds"/>.</summary>
    public bool CurrentLimitsBranches => tenant?.LimitsBranches ?? false;

    public List<Guid> CurrentBranchIds => [.. tenant?.BranchIds ?? []];

    /// <summary>
    /// MC-03 D7: las citas y los bloqueos, con el alcance de sede, salvo en la agenda propia ("Mi agenda" sin "Citas"):
    /// el médico ve sus citas en todas las sedes.
    /// </summary>
    public bool CurrentLimitsAgendaBranches => CurrentLimitsBranches && !(tenant?.LimitsAgenda ?? false);

    /// <summary>MC-03 D6: la historia clínica se limita a <see cref="CurrentOwnPatientIds"/>.</summary>
    public bool CurrentLimitsHistory => tenant?.LimitsHistory ?? false;

    public List<Guid> CurrentOwnPatientIds => [.. tenant?.OwnPatientIds ?? []];

    /// <summary>MC-03 D6: ¿la historia de este paciente está fuera de lo que ve la sesión? (responde 404, como si no existiera)</summary>
    public bool HidesHistoryOf(Guid patientId) => CurrentLimitsHistory && !CurrentOwnPatientIds.Contains(patientId);

    public DbSet<Treatment> Treatments => Set<Treatment>();
    public DbSet<TreatmentConsumption> TreatmentConsumptions => Set<TreatmentConsumption>();
    public DbSet<TreatmentAssignment> TreatmentAssignments => Set<TreatmentAssignment>();

    // auth
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<AccessRequest> AccessRequests => Set<AccessRequest>();
    public DbSet<AccessRole> AccessRoles => Set<AccessRole>();
    public DbSet<StaffMemberAccessRole> StaffMemberAccessRoles => Set<StaffMemberAccessRole>();
    public DbSet<Modules.Platform.PlatformAdmin> PlatformAdmins => Set<Modules.Platform.PlatformAdmin>();
    public DbSet<UserRecoveryCode> UserRecoveryCodes => Set<UserRecoveryCode>();

    // PL-03: los textos legales (globales), y las aceptaciones y avisos de cada clínica.
    public DbSet<Modules.Legal.LegalDocument> LegalDocuments => Set<Modules.Legal.LegalDocument>();
    public DbSet<Modules.Legal.LegalAcceptance> LegalAcceptances => Set<Modules.Legal.LegalAcceptance>();
    public DbSet<Modules.Legal.LegalNotification> LegalNotifications => Set<Modules.Legal.LegalNotification>();
    public DbSet<ProfessionalType> ProfessionalTypes => Set<ProfessionalType>();
    public DbSet<Specialty> Specialties => Set<Specialty>();
    public DbSet<SpecialtyProfessionalType> SpecialtyProfessionalTypes => Set<SpecialtyProfessionalType>();
    public DbSet<ProfessionalSpecialty> ProfessionalSpecialties => Set<ProfessionalSpecialty>();
    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();
    public DbSet<StaffBranchAssignment> StaffBranchAssignments => Set<StaffBranchAssignment>();
    public DbSet<ProfessionalAbsence> ProfessionalAbsences => Set<ProfessionalAbsence>();

    // inventory
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<InventoryStock> InventoryStocks => Set<InventoryStock>();
    public DbSet<StockLot> StockLots => Set<StockLot>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<SterilizationCycle> SterilizationCycles => Set<SterilizationCycle>();
    public DbSet<SterilizationCycleItem> SterilizationCycleItems => Set<SterilizationCycleItem>();

    // patients
    public DbSet<Patient> Patients => Set<Patient>();

    // appointments
    public DbSet<Professional> Professionals => Set<Professional>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<ScheduleBlock> ScheduleBlocks => Set<ScheduleBlock>();

    // clinical-history
    public DbSet<ClinicalRecord> ClinicalRecords => Set<ClinicalRecord>();
    public DbSet<ClinicalRecordVersion> ClinicalRecordVersions => Set<ClinicalRecordVersion>();
    public DbSet<ClinicalEncounter> ClinicalEncounters => Set<ClinicalEncounter>();
    public DbSet<EncounterNote> EncounterNotes => Set<EncounterNote>();
    public DbSet<ClinicalAttachment> ClinicalAttachments => Set<ClinicalAttachment>();
    public DbSet<ArchiveCategory> ArchiveCategories => Set<ArchiveCategory>();
    public DbSet<ArchiveTag> ArchiveTags => Set<ArchiveTag>();
    public DbSet<ClinicalAttachmentTag> ClinicalAttachmentTags => Set<ClinicalAttachmentTag>();
    public DbSet<ClinicalAttachmentAudit> ClinicalAttachmentAudit => Set<ClinicalAttachmentAudit>();

    // institution
    public DbSet<InstitutionProfile> Institutions => Set<InstitutionProfile>();
    public DbSet<InstitutionBranch> InstitutionBranches => Set<InstitutionBranch>();

    // messaging (servicio de mensajería: docs/estructura-base.md § 13)
    public DbSet<MessageChannel> MessageChannels => Set<MessageChannel>();
    public DbSet<OutboundMessage> OutboundMessages => Set<OutboundMessage>();
    public DbSet<MessageTemplate> MessageTemplates => Set<MessageTemplate>();
    public DbSet<MessageVariable> MessageVariables => Set<MessageVariable>();
    public DbSet<MessageTemplateVariable> MessageTemplateVariables => Set<MessageTemplateVariable>();
    public DbSet<MessageContingencyRule> MessageContingencyRules => Set<MessageContingencyRule>();
    public DbSet<InstitutionEmailSettings> InstitutionEmailSettings => Set<InstitutionEmailSettings>();
    public DbSet<InstitutionWhatsAppSettings> InstitutionWhatsAppSettings => Set<InstitutionWhatsAppSettings>();

    // finance
    public DbSet<FinancialPayment> FinancialPayments => Set<FinancialPayment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Extensión de PostgreSQL para buscar sin distinguir tildes (TextSearch.Unaccent).
        modelBuilder.HasPostgresExtension("unaccent");
        modelBuilder.HasDbFunction(typeof(TextSearch).GetMethod(nameof(TextSearch.Unaccent))!)
            .HasName("unaccent")
            .IsBuiltIn();

        // Aplica todas las clases IEntityTypeConfiguration del proyecto
        // (por ejemplo, TreatmentConfiguration) sin tener que listarlas una por una.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // MC-01: cada clínica ve solo lo suyo.
        TenantQueryFilters.Apply(modelBuilder, this);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        TenantQueryFilters.Guard(ChangeTracker, CurrentInstitutionId);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        TenantQueryFilters.Guard(ChangeTracker, CurrentInstitutionId);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}
