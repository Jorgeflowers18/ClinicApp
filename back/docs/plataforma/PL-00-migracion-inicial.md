# PL-00: una sola migración inicial, sin clínica fantasma

- **Estado:** ✅ Hecha el 2027-01-02 (`20270102140300_Inicial`). Lo vigente ya está en `estructura-base.md` § 15, `back/README.md` y `pruebas.md`; este archivo queda como registro hasta cerrar la carpeta. Decisión P10 aprobada el 2026-12-28.
- **Además de lo previsto:** se quitaron los ids fijos de los roles de sistema (`AccessRole.AdminId`, `RecepcionId`, `MedicoId`), que solo usaban las pruebas; las pruebas leen los ids reales con `ApiFactory.ClinicId`, `ApiFactory.RoleId` y `ApiFactory.TemplateId`. `Seed:AdminEmail` ahora exige `Seed:InstitutionSlug`.
- **Comparación de esquemas:** las 51 tablas, sus índices, checks y llaves foráneas son iguales. Las únicas diferencias son 17 valores por defecto de columnas (`DEFAULT ''`, `-infinity`, `0`, `true`, `false`) que las migraciones viejas ponían al agregar columnas a tablas con filas; el modelo no los declara y EF siempre envía esas columnas. Los tres catálogos globales tienen las mismas filas.
- **Responsable:** Jorge Flores.
- **Depende de:** nada. Va primero, porque las demás fases crean migraciones encima de esta.
- **Se hace una sola vez y antes del primer despliegue a producción.** Después, cada cambio vuelve a ser una migración nueva.

## Por qué

Las 32 migraciones de `back/src/ClinicApp.Api/Data/Migrations/` cuentan la historia del proyecto. La app empezó con una sola clínica, y `MultiClinica` agregó `institution_id` a 28 tablas. Para darle una clínica a todo lo que ya existía, creó "ClinicApp Odontología" (`demo`, `InstitutionProfile.DemoId`, `…0000c1`). Una base nueva aplica toda esa historia y termina con esa clínica, aunque nadie la use.

Como producción todavía no existe, se reemplazan las 32 por una sola, `Inicial`, generada con el modelo de hoy. Una base nueva queda **sin ninguna clínica**.

## Lo que se revisó antes de escribir este plan

- **El SQL a mano de las migraciones solo mueve datos.** Inserta, actualiza y crea tablas temporales de paso (`mc01_*`). No crea funciones, disparadores, índices ni restricciones que el modelo no tenga.
- **La extensión `unaccent` y la función `TextSearch.Unaccent`** están en el modelo (`AppDbContext`: `HasPostgresExtension` y `HasDbFunction`), así que la migración nueva las genera.
- **Lo que se siembra con `HasData` hoy:**

| Catálogo | Dónde | ¿De una clínica? | Qué se hace |
|---|---|---|---|
| `message_channels` | `MessagingEntities.cs` | No | Se queda |
| `message_variables` | `MessageTemplates.cs` | No | Se queda |
| `message_contingency_rules` | `ContingencyRules.cs` | No | Se queda |
| `message_templates` | `MessageTemplates.cs` (con `InstitutionId = DemoId`) | **Sí** | **Se quita el `HasData`.** Cada clínica recibe sus plantillas con `InstitutionProvisioning`, que ya copia `MessageTemplateSeed`. |
| `message_template_variables` | `MessageTemplates.cs` (`TemplateVariableRows`) | **Sí** (son de cada plantilla) | **Se quita el `HasData`**, por lo mismo. |

- **Los roles de sistema, la sede principal y el correo de la clínica** hoy los inserta el SQL de las migraciones para la clínica `demo`. Con la migración nueva no se insertan: los crea `InstitutionProvisioning`.

## Cambios

| Archivo | Cambio |
|---|---|
| `Data/Migrations/*` | Se borran las 32 migraciones y el `AppDbContextModelSnapshot.cs`. Se genera `Inicial` con `dotnet ef migrations add Inicial`. |
| `Modules/Messaging/MessageTemplates.cs` | Se quita el `HasData` de `MessageTemplateConfiguration` y de `MessageTemplateVariableConfiguration`. `MessageTemplateSeed` se queda: lo usa `InstitutionProvisioning`. |
| `Modules/Institution/InstitutionEntities.cs` | Se quita `InstitutionProfile.DemoId`. |
| `Modules/Institution/InstitutionSeeder.cs` | En desarrollo, crea con `InstitutionProvisioning` la clínica de desarrollo y la "Clínica prueba" (`prueba`), si no existen. La de desarrollo **conserva el nombre "ClinicApp Odontología" y el código `demo`**, porque las pruebas los usan (`front/tests/helpers/api.ts`, `access-requests.spec.ts` y `AccessRequestsTests`). Solo cambia su id, que ya no es fijo. La parte de `Seed:Institution*` se queda hasta PL-05, pero ya no "toma la primera clínica": crea una nueva. |
| `Modules/Auth/UserSeeder.cs` | Las cuentas de desarrollo van a la clínica `demo`, que se busca por su código y no por `DemoId`. La parte de `Seed:Admin*` se queda hasta PL-05 y usa la clínica de `Seed:InstitutionSlug`; sin ella, no crea el admin. |
| `Modules/Appointments/CatalogSeeder.cs` | Usa la clínica `demo`, por su código. |
| `Modules/Messaging/ChannelSettingsImport.cs` | Sin `Seed:InstitutionSlug` y sin clínicas, no hace nada. Se borra en PL-05. |
| `tests/ClinicApp.Api.Tests/Infrastructure/ApiFactory.cs` | Después de `EnsureDeletedAsync` y `MigrateAsync`, crea la clínica de las pruebas con `InstitutionProvisioning`, con el nombre "ClinicApp Odontología" y el código `demo` como hoy, y expone su id (por ejemplo, `ApiFactory.ClinicId`). |
| Pruebas que usan `DemoId` (16 usos en 7 archivos) | Usan `ApiFactory.ClinicId`. |
| `front/tests/global-setup.ts` y E2E | No cambian: la clínica de desarrollo conserva su nombre y su código, y las cuentas son las mismas. Revisar que ninguna use el id fijo. |

## Cómo se hace

1. **Avisar al equipo** y confirmar que nadie tenga migraciones sin subir en otra rama.
2. **Guardar el esquema de hoy:** crear una base temporal `clinicapp_pl00_antes`, aplicarle las 32 migraciones y guardar `pg_dump --schema-only`.
3. **Hacer los cambios** de la tabla y generar `Inicial`.
4. **Guardar el esquema nuevo:** crear `clinicapp_pl00_despues`, aplicar `Inicial` y guardar su `pg_dump --schema-only`.
5. **Comparar los dos esquemas.** Las únicas diferencias aceptables son los nombres de las migraciones en `__EFMigrationsHistory`, el orden de las sentencias y los valores por defecto `…0000c1` que `MultiClinica` puso en `institution_id`, que ya no deben existir. Cualquier otra diferencia se corrige antes de seguir.
6. **Comparar los catálogos globales:** las filas de `message_channels`, `message_variables` y `message_contingency_rules` son las mismas en las dos bases.
7. **Borrar las dos bases temporales.**
8. **Volver a crear la base de desarrollo** (`clinicapp`): borrarla, aplicar `Inicial` y arrancar la API en desarrollo para que se creen las clínicas y las cuentas.

## Pruebas

- **Back:** pasan todas. Una prueba nueva: con una base recién migrada, `institutions` está vacía y existen los catálogos globales.
- **Front:** `tsc`, lint, pruebas unitarias y E2E (con `clinicapp_e2e`, que se crea y se borra en cada corrida).
- **Desarrollo:** al arrancar la API con una base vacía, se crean las clínicas `demo` y `prueba`, con las 5 cuentas, los 3 profesionales y los 3 consultorios de siempre.

## Para el equipo, después del commit

Cada desarrollador vuelve a crear su base local una vez:

```bash
cd back
docker exec clinicapp-db psql -U clinicapp -d postgres -c "DROP DATABASE clinicapp;" -c "CREATE DATABASE clinicapp;"
dotnet ef database update --project src/ClinicApp.Api
```

Los datos de desarrollo son ficticios, así que no se pierde nada real.

## Al terminar

- **`estructura-base.md`:** la sección de migraciones dice que la historia empieza en `Inicial` (2026-12) y que una base nueva no tiene clínicas. Se quitan las menciones a `DemoId` y a la clínica `demo`.
- **`back/README.md`:** los pasos para volver a crear la base local.
