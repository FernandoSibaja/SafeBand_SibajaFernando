using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SafeBand.api.Models;

namespace SafeBand.api.Data;
public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<Usuario>(options)
{
    // Cada DbSet = una tabla
    public DbSet<Zona> Zonas => Set<Zona>();
    public DbSet<Nodo> Nodos => Set<Nodo>();
    public DbSet<Alumno> Alumnos => Set<Alumno>();
    public DbSet<Grupo> Grupos => Set<Grupo>();
    public DbSet<Tutor> Tutores => Set<Tutor>();
    public DbSet<TutorAlumno> TutoresAlumnos => Set<TutorAlumno>();
    public DbSet<Invitacion> Invitaciones => Set<Invitacion>();
    public DbSet<Pulsera> Pulseras => Set<Pulsera>();
    public DbSet<AsignacionPulsera> AsignacionesPulsera => Set<AsignacionPulsera>();
    public DbSet<HorarioAlumno> HorariosAlumno => Set<HorarioAlumno>();
    public DbSet<LecturaBle> LecturasBle => Set<LecturaBle>();
    public DbSet<Alerta> Alertas => Set<Alerta>();
    public DbSet<Busqueda> Busquedas => Set<Busqueda>();
    public DbSet<PersonaAutorizada> PersonasAutorizadas => Set<PersonaAutorizada>();
    public DbSet<AutorizacionRecogida> AutorizacionesRecogida => Set<AutorizacionRecogida>();
    public DbSet<Recogida> Recogidas => Set<Recogida>();
    public DbSet<DatosEscuela> DatosEscuela => Set<DatosEscuela>();

    // Reglas extra que EF no puede adivinar por convención
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Primero la configuración de Identity (tablas AspNet*); sin esta línea fallan las migraciones
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Usuario>(e =>
        {
            e.Property(u => u.NombreMostrar).HasMaxLength(150);
            e.Property(u => u.TelegramCodigo).HasMaxLength(32);
            // Un registro de Tutor solo puede tener una cuenta
            e.HasIndex(u => u.TutorId).IsUnique().HasFilter("[TutorId] IS NOT NULL");
            e.HasOne(u => u.Tutor).WithMany().HasForeignKey(u => u.TutorId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Zona>(e =>
        {
            e.Property(z => z.Nombre).HasMaxLength(100);
            e.Property(z => z.Tipo).HasConversion<string>().HasMaxLength(20); // guarda "Salon" en vez de 0
            e.Property(z => z.Ubicacion).HasConversion<string>().HasMaxLength(20); // "PorNodo", "Triangulacion" o NULL (automático)
            e.HasIndex(z => z.Nombre).IsUnique();
        });

        modelBuilder.Entity<Nodo>(e =>
        {
            e.Property(n => n.Codigo).HasMaxLength(50);
            e.Property(n => n.Descripcion).HasMaxLength(200);
            e.HasIndex(n => n.Codigo).IsUnique();
            // No se puede borrar una zona si todavía tiene nodos
            e.HasOne(n => n.Zona).WithMany(z => z.Nodos).HasForeignKey(n => n.ZonaId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Alumno>(e =>
        {
            e.Property(a => a.Nombres).HasMaxLength(100);
            e.Property(a => a.ApellidoPaterno).HasMaxLength(100);
            e.Property(a => a.ApellidoMaterno).HasMaxLength(100);
            e.Property(a => a.Matricula).HasMaxLength(30);
            // Matrícula única solo entre los que sí la tienen
            e.HasIndex(a => a.Matricula).IsUnique().HasFilter("[Matricula] IS NOT NULL");
        });

        modelBuilder.Entity<Grupo>(e =>
        {
            e.Property(g => g.Nombre).HasMaxLength(50);
            e.HasIndex(g => g.Nombre).IsUnique();
            // Si desaparece el salón o la cuenta del maestro, el grupo queda sin ellos (no se borra)
            e.HasOne(g => g.Zona).WithMany().HasForeignKey(g => g.ZonaId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(g => g.Maestro).WithMany().HasForeignKey(g => g.MaestroId)
                .OnDelete(DeleteBehavior.SetNull);
            // Si se borra un grupo, sus alumnos quedan sin grupo
            e.HasMany(g => g.Alumnos).WithOne(a => a.Grupo).HasForeignKey(a => a.GrupoId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Tutor>(e =>
        {
            e.Property(t => t.Nombres).HasMaxLength(100);
            e.Property(t => t.ApellidoPaterno).HasMaxLength(100);
            e.Property(t => t.ApellidoMaterno).HasMaxLength(100);
            e.Property(t => t.Email).HasMaxLength(200);
            e.Property(t => t.Telefono).HasMaxLength(20);
            e.HasIndex(t => t.Email).IsUnique();   // un correo = un tutor
        });

        modelBuilder.Entity<Invitacion>(e =>
        {
            e.ToTable("Invitaciones");
            e.Property(i => i.CodigoHash).HasMaxLength(200);
            e.HasOne(i => i.Tutor).WithMany(t => t.Invitaciones).HasForeignKey(i => i.TutorId)
                .OnDelete(DeleteBehavior.Cascade);
            // Restrict: SQL Server no permite dos caminos de borrado en cascada (Tutor → Usuario → Invitación)
            e.HasOne(i => i.Usuario).WithMany().HasForeignKey(i => i.UsuarioId)
                .OnDelete(DeleteBehavior.Restrict);
            // Es de un tutor o de alguien del personal, nunca de los dos ni de ninguno
            e.ToTable(t => t.HasCheckConstraint("CK_Invitaciones_TutorOUsuario",
                "([TutorId] IS NULL AND [UsuarioId] IS NOT NULL) OR ([TutorId] IS NOT NULL AND [UsuarioId] IS NULL)"));
        });

        modelBuilder.Entity<TutorAlumno>(e =>
        {
            e.ToTable("TutoresAlumnos");
            // Llave compuesta: el mismo vínculo tutor-alumno no puede repetirse
            e.HasKey(ta => new { ta.TutorId, ta.AlumnoId });
            e.Property(ta => ta.Parentesco).HasMaxLength(50);
            // Si se borra un tutor o un alumno, se borran sus vínculos (no el otro lado)
            e.HasOne(ta => ta.Tutor).WithMany(t => t.Alumnos).HasForeignKey(ta => ta.TutorId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(ta => ta.Alumno).WithMany(a => a.Tutores).HasForeignKey(ta => ta.AlumnoId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Pulsera>(e =>
        {
            e.Property(p => p.IdentificadorBle).HasMaxLength(50);
            e.Property(p => p.UidNfc).HasMaxLength(32);
            e.HasIndex(p => p.IdentificadorBle).IsUnique();
            // Único solo entre las que sí tienen UID (varias pueden estar en null)
            e.HasIndex(p => p.UidNfc).IsUnique().HasFilter("[UidNfc] IS NOT NULL");
            // Si se borra un alumno, sus pulseras quedan sin asignar (AlumnoId = null) en vez de borrarse
            e.HasOne(p => p.Alumno).WithMany(a => a.Pulseras).HasForeignKey(p => p.AlumnoId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AsignacionPulsera>(e =>
        {
            e.ToTable("AsignacionesPulsera");
            e.Property(a => a.Motivo).HasConversion<string>().HasMaxLength(20);
            // Historial: no se borra en cascada
            e.HasOne(a => a.Pulsera).WithMany().HasForeignKey(a => a.PulseraId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(a => a.Alumno).WithMany().HasForeignKey(a => a.AlumnoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(a => a.AsignadaPor).WithMany().HasForeignKey(a => a.AsignadaPorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(a => a.LiberadaPor).WithMany().HasForeignKey(a => a.LiberadaPorId).OnDelete(DeleteBehavior.Restrict);
            // "¿Cuál es la asignación abierta de esta pulsera?"
            e.HasIndex(a => new { a.PulseraId, a.Fin });
        });

        modelBuilder.Entity<DatosEscuela>(e =>
        {
            e.ToTable("DatosEscuela");
            e.Property(d => d.Id).ValueGeneratedNever();   // siempre la fila 1
            e.Property(d => d.Nombre).HasMaxLength(150);
            e.Property(d => d.Telefono).HasMaxLength(20);
        });

        modelBuilder.Entity<HorarioAlumno>(e =>
        {
            e.ToTable("HorariosAlumno");
            e.Property(h => h.Dia).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(h => new { h.AlumnoId, h.Dia }).IsUnique();   // una fila por día
            e.HasOne(h => h.Alumno).WithMany().HasForeignKey(h => h.AlumnoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(h => h.CambiadoPor).WithMany().HasForeignKey(h => h.CambiadoPorId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Alerta>(e =>
        {
            e.Property(a => a.Tipo).HasConversion<string>().HasMaxLength(30);
            e.Property(a => a.DesactivadaDesde).HasConversion<string>().HasMaxLength(20);
            // Las alertas son historial: no se borran en cascada
            e.HasOne(a => a.Alumno).WithMany().HasForeignKey(a => a.AlumnoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(a => a.Zona).WithMany().HasForeignKey(a => a.ZonaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(a => a.DesactivadaPor).WithMany().HasForeignKey(a => a.DesactivadaPorId).OnDelete(DeleteBehavior.Restrict);
            // "¿Tiene este alumno una alerta activa?" se pregunta con cada lectura
            e.HasIndex(a => new { a.AlumnoId, a.Tipo, a.Fin });
        });

        modelBuilder.Entity<PersonaAutorizada>(e =>
        {
            e.ToTable("PersonasAutorizadas");
            e.Property(p => p.Nombre).HasMaxLength(150);
            e.Property(p => p.Parentesco).HasMaxLength(50);
            e.Property(p => p.Telefono).HasMaxLength(20);
            e.Property(p => p.PinHash).HasMaxLength(200);
            e.Property(p => p.UidNfc).HasMaxLength(32);
            e.HasIndex(p => p.UidNfc).IsUnique().HasFilter("[UidNfc] IS NOT NULL");
            e.HasOne(p => p.Tutor).WithMany().HasForeignKey(p => p.TutorId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AutorizacionRecogida>(e =>
        {
            e.ToTable("AutorizacionesRecogida");
            e.HasKey(a => new { a.PersonaId, a.AlumnoId });
            e.HasOne(a => a.Persona).WithMany(p => p.Alumnos).HasForeignKey(a => a.PersonaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(a => a.Alumno).WithMany().HasForeignKey(a => a.AlumnoId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Recogida>(e =>
        {
            e.Property(r => r.Resultado).HasConversion<string>().HasMaxLength(20);
            e.Property(r => r.Terminal).HasMaxLength(50);
            // Historial: no se borra en cascada
            e.HasOne(r => r.Alumno).WithMany().HasForeignKey(r => r.AlumnoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(r => r.Persona).WithMany().HasForeignKey(r => r.PersonaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(r => r.RegistradaPor).WithMany().HasForeignKey(r => r.RegistradaPorId).OnDelete(DeleteBehavior.Restrict);
            // "¿Ya lo recogieron hoy?"
            e.HasIndex(r => new { r.AlumnoId, r.Hora });
        });

        modelBuilder.Entity<Busqueda>(e =>
        {
            e.Property(b => b.Origen).HasConversion<string>().HasMaxLength(20);
            // Historial: no se borran en cascada
            e.HasOne(b => b.Alumno).WithMany().HasForeignKey(b => b.AlumnoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(b => b.IniciadaPor).WithMany().HasForeignKey(b => b.IniciadaPorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(b => b.TerminadaPor).WithMany().HasForeignKey(b => b.TerminadaPorId).OnDelete(DeleteBehavior.Restrict);
            // "¿Qué pulseras están en búsqueda?" se pregunta con cada lectura
            e.HasIndex(b => new { b.Fin, b.AlumnoId });
        });

        modelBuilder.Entity<LecturaBle>(e =>
        {
            e.ToTable("LecturasBle");
            // Índices para las consultas más comunes: "últimas lecturas" y "lecturas de una pulsera"
            e.HasIndex(l => l.Timestamp);
            e.HasIndex(l => new { l.PulseraId, l.Timestamp });
            // Las lecturas son historial: no se borran en cascada
            e.HasOne(l => l.Nodo).WithMany().HasForeignKey(l => l.NodoId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(l => l.Pulsera).WithMany().HasForeignKey(l => l.PulseraId)
                .OnDelete(DeleteBehavior.Restrict);
            // El alumno que traía la pulsera en ese momento (historial fijo)
            e.HasOne(l => l.Alumno).WithMany().HasForeignKey(l => l.AlumnoId)
                .OnDelete(DeleteBehavior.Restrict);
            // Para consultas como "¿dónde estuvo Ana hoy?"
            e.HasIndex(l => new { l.AlumnoId, l.Timestamp });
        });
    }
}
