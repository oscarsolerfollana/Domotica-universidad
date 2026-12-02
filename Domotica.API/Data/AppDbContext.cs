using Domotica.API.Data.Entities;
using Domotica.Shared.Models;
using Microsoft.EntityFrameworkCore;

namespace Domotica.API.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
        {
        }

        /// <summary>
        /// Inicializa el esquema de la base de datos. Debe llamarse una única vez al arranque
        /// de la aplicación desde Program.cs, nunca desde el constructor.
        /// </summary>
        public void Initialize()
        {
            Database.EnsureCreated();
            ApplyPendingAlterations();
        }

        /// <summary>
        /// Añade columnas nuevas que no estaban en el esquema original sin borrar datos.
        /// </summary>
        private void ApplyPendingAlterations()
        {
            var conn = Database.GetDbConnection();
            // Solo se cierra al final si la abrimos aquí (con SQLite en memoria, cerrarla borra la BD)
            bool abiertaAqui = conn.State != System.Data.ConnectionState.Open;
            if (abiertaAqui) conn.Open();
            using var cmd = conn.CreateCommand();

            void AddColumnIfMissing(string table, string column, string definition)
            {
                cmd.CommandText = $"PRAGMA table_info({table})";
                using var reader = cmd.ExecuteReader();
                bool found = false;
                while (reader.Read())
                    if (reader.GetString(1) == column) { found = true; break; }
                reader.Close();
                if (!found)
                {
                    cmd.CommandText = $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {definition}";
                    cmd.ExecuteNonQuery();
                }
            }

            AddColumnIfMissing("HomeElementBindings", "IsStateChangeProperty", "INTEGER NOT NULL DEFAULT 0");
            AddColumnIfMissing("HomeElementBindings", "StateValueOn", "TEXT NULL");
            AddColumnIfMissing("HomeElementBindings", "StateOperatorOn", "TEXT NOT NULL DEFAULT '='");
            AddColumnIfMissing("HomeElementBindings", "StateValueOff", "TEXT NULL");
            AddColumnIfMissing("HomeElementBindings", "StateOperatorOff", "TEXT NOT NULL DEFAULT '='");

            // Crear tabla HomeElementMacros si no existe
            cmd.CommandText =
                "CREATE TABLE IF NOT EXISTS \"HomeElementMacros\" (" +
                "\"Id\" TEXT NOT NULL CONSTRAINT \"PK_HomeElementMacros\" PRIMARY KEY," +
                "\"HomeElementId\" TEXT NOT NULL," +
                "\"Name\" TEXT NOT NULL," +
                "\"DevicePhysicalId\" TEXT NOT NULL," +
                "\"PropertyName\" TEXT NOT NULL," +
                "\"Value\" TEXT NOT NULL," +
                "CONSTRAINT \"FK_HomeElementMacros_HomeElements_HomeElementId\" " +
                "FOREIGN KEY (\"HomeElementId\") REFERENCES \"HomeElements\" (\"Id\") ON DELETE CASCADE)";
            cmd.ExecuteNonQuery();

            // Crear tabla Scenes si no existe
            cmd.CommandText =
                "CREATE TABLE IF NOT EXISTS \"Scenes\" (" +
                "\"Id\" TEXT NOT NULL CONSTRAINT \"PK_Scenes\" PRIMARY KEY," +
                "\"Name\" TEXT NOT NULL)";
            cmd.ExecuteNonQuery();

            // Crear tabla Alerts si no existe
            cmd.CommandText =
                "CREATE TABLE IF NOT EXISTS \"Alerts\" (" +
                "\"Id\" TEXT NOT NULL CONSTRAINT \"PK_Alerts\" PRIMARY KEY," +
                "\"Title\" TEXT NOT NULL," +
                "\"Message\" TEXT NOT NULL," +
                "\"Severity\" INTEGER NOT NULL DEFAULT 0," +
                "\"RuleName\" TEXT NOT NULL," +
                "\"CreatedAt\" TEXT NOT NULL)";
            cmd.ExecuteNonQuery();

            AddColumnIfMissing("Alerts", "Dismissed",   "INTEGER NOT NULL DEFAULT 0");
            AddColumnIfMissing("Alerts", "DismissedAt", "TEXT NULL");

            // Un único valor por dispositivo y propiedad. Antes de crear el índice se eliminan
            // los duplicados que hubieran podido quedar de versiones anteriores.
            cmd.CommandText =
                "DELETE FROM \"DevicePropertyValues\" WHERE \"Id\" NOT IN (" +
                "SELECT MAX(\"Id\") FROM \"DevicePropertyValues\" GROUP BY \"DeviceId\", \"PropertyName\")";
            cmd.ExecuteNonQuery();
            cmd.CommandText =
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_DevicePropertyValues_DeviceId_PropertyName\" " +
                "ON \"DevicePropertyValues\" (\"DeviceId\", \"PropertyName\")";
            cmd.ExecuteNonQuery();

            // Histórico de lecturas (RF15)
            cmd.CommandText =
                "CREATE TABLE IF NOT EXISTS \"PropertyReadings\" (" +
                "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_PropertyReadings\" PRIMARY KEY AUTOINCREMENT," +
                "\"DeviceId\" TEXT NOT NULL," +
                "\"PropertyName\" TEXT NOT NULL," +
                "\"Value\" TEXT NOT NULL," +
                "\"NumericValue\" REAL NULL," +
                "\"TimestampUtc\" TEXT NOT NULL)";
            cmd.ExecuteNonQuery();
            cmd.CommandText =
                "CREATE INDEX IF NOT EXISTS \"IX_PropertyReadings_DeviceId_PropertyName_TimestampUtc\" " +
                "ON \"PropertyReadings\" (\"DeviceId\", \"PropertyName\", \"TimestampUtc\")";
            cmd.ExecuteNonQuery();

            // Usuarios (RNF06)
            cmd.CommandText =
                "CREATE TABLE IF NOT EXISTS \"Users\" (" +
                "\"Id\" TEXT NOT NULL CONSTRAINT \"PK_Users\" PRIMARY KEY," +
                "\"Username\" TEXT NOT NULL," +
                "\"PasswordHash\" TEXT NOT NULL," +
                "\"Role\" TEXT NOT NULL," +
                "\"CreatedAtUtc\" TEXT NOT NULL)";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Users_Username\" ON \"Users\" (\"Username\")";
            cmd.ExecuteNonQuery();

            if (abiertaAqui) conn.Close();
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<DeviceProperty>()
                .HasIndex(c => new { c.DeviceId, c.PropertyName })
                .IsUnique();

            modelBuilder.Entity<DevicePropertyValue>()
                .HasIndex(v => new { v.DeviceId, v.PropertyName })
                .IsUnique();

            modelBuilder.Entity<AppUser>()
                .HasIndex(u => u.Username)
                .IsUnique();

            modelBuilder.Entity<PropertyReading>()
                .HasIndex(r => new { r.DeviceId, r.PropertyName, r.TimestampUtc });

            modelBuilder.Entity<DeviceProperty>()
                .HasOne(c => c.Settings)
                .WithOne(s => s.Property)
                .HasForeignKey<DevicePropertySettings>(s => s.PropertyId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<HomeElement>()
                .HasMany(e => e.Bindings)
                .WithOne(b => b.HomeElement)
                .HasForeignKey(b => b.HomeElementId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<HomeElement>()
                .HasMany(e => e.Macros)
                .WithOne(m => m.HomeElement)
                .HasForeignKey(m => m.HomeElementId)
                .OnDelete(DeleteBehavior.Cascade);
        }

        public DbSet<SensorState> SensorStates => Set<SensorState>();
        public DbSet<PropertyReading> PropertyReadings => Set<PropertyReading>();
        public DbSet<AppUser> Users => Set<AppUser>();
        public DbSet<Domotica.API.Data.Entities.AlertState> AlertaStates => Set<Domotica.API.Data.Entities.AlertState>();
        public DbSet<HomeModeState> HomeModes => Set<HomeModeState>();
        public DbSet<ZigbeePhysicalDevice> ZigbeeDevices => Set<ZigbeePhysicalDevice>();
        public DbSet<Camera> Cameras => Set<Camera>();
        public DbSet<AutomationRule> AutomationRules => Set<AutomationRule>();
        public DbSet<AutomationContextState> AutomationContextStates => Set<AutomationContextState>();
        public DbSet<DeviceProperty> DeviceProperties => Set<DeviceProperty>();
        public DbSet<DevicePropertySettings> DevicePropertySettings => Set<DevicePropertySettings>();
        public DbSet<DevicePropertyValue> DevicePropertyValues => Set<DevicePropertyValue>();
        public DbSet<HomeElement> HomeElements => Set<HomeElement>();
        public DbSet<HomeElementBinding> HomeElementBindings => Set<HomeElementBinding>();
        public DbSet<HomeElementMacro> HomeElementMacros => Set<HomeElementMacro>();
        public DbSet<Scene> Scenes => Set<Scene>();
        public DbSet<Alert> Alerts => Set<Alert>();
    }
}

