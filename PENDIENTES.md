# Pendientes y avance

Última actualización: 9 de noviembre de 2026

## Decisiones tomadas

- Multiempresa: el **super administrador** crea empresas y define cómo se les cobra; no ve empleados ni asistencia de las empresas.
- Cobro por empresa: mensual, trimestral, semestral, anual o de por vida. Editable con nuevo monto y fecha de inicio; cada cambio queda en un historial inmutable (quién, cuándo, valores anteriores y motivo).
- Ingresos = esquemas de cobro vigentes de empresas activas, normalizados por mes. **No se registran pagos recibidos** (decisión pendiente del cliente).
- Base de datos limpia en PostgreSQL, sin histórico. Sistema anterior solo para consulta.
- **PDF nativo con SkiaSharp** (MIT, mantenido por Microsoft y la .NET Foundation; es el motor gráfico de Chrome). Vectorial, con la tipografía Inter (SIL OFL) incrustada, paginado con encabezado repetido y folio "Página X de Y", colores de la empresa y horarios en su zona horaria. Se descartaron PDFsharp/iText (AGPL), QuestPDF (licencia de pago por umbral de ingresos) y PdfSharpCore (dependencia con vulnerabilidades conocidas).
- **Excel con ClosedXML** (MIT): hoja de detalle filtrable, hoja de resumen por empleado con totales y escala de color de puntualidad.
- Sin MediatR ni AutoMapper (licencia comercial).
- Hosting: IIS con ASP.NET Core Hosting Bundle 10. El grupo de aplicaciones debe quedar en modo `AlwaysRunning` para que el cierre diario de asistencia no se detenga.
- Apps móviles (APK/IPA): fase 2. La API ya está documentada y lista para consumirla.

## Backend

- [x] Dominio, motor de asistencia (entrada, salida a comer, regreso, salida), secuencia de accesos, geocerca con modo estricto
- [x] Empleados, políticas (alta y **edición**), festivos, sedes con mapa, reporte de asistencia
- [x] Cierre diario automático de asistencia
- [x] Plataforma: empresas, cobros con historial, suspensión, indicadores de ingresos
- [x] Identity + JWT + refresh rotativo con detección de reutilización, contraseña temporal obligatoria de cambiar
- [x] **Correo** (MailKit): bienvenida con contraseña temporal y recuperación de contraseña (enlace de un solo uso, vence en minutos, no revela si el correo existe)
- [x] **Reportes PDF y Excel** generados en el servidor
- [x] **Carga masiva de empleados** desde Excel: plantilla con validaciones e instrucciones; crea la cuenta de cada empleado con contraseña temporal aleatoria y le envía su acceso. Si alguna fila tiene error no se guarda ninguna (todo o nada) y se reporta cada fila
- [x] **Row-Level Security en PostgreSQL** (8 tablas, `FORCE`): segunda barrera de aislamiento por debajo de EF Core. Login y recuperación consultan acotados a la empresa del propio usuario; solo el worker, las semillas y el super administrador usan el alcance de sistema, de forma explícita
- [x] Pruebas: dominio, aplicación, infraestructura (PDF, Excel, plantilla, contraseñas) e **integración contra PostgreSQL real** (`scripts/test-integration.ps1`)
- [x] **Tiempo real (SignalR)**: cada acceso se difunde a administradores y supervisores de la empresa y a los demás dispositivos del empleado. Canal solo de escucha, grupos asignados por el servidor según el token, reconexión automática; si falla el aviso, el registro no se pierde
- [x] **Identidad por empresa**: colores con validación de contraste WCAG (servidor y navegador) y logo PNG/JPEG/WebP (verificado por firma binaria, sin SVG) guardado en la base con RLS; el logo aparece en la interfaz y en el PDF
- [x] **Supervisores y roles**: Empleado / Supervisor / Administrador por empleado; el supervisor ve y gestiona solo a su equipo (lista, asistencia, reportes, registro de accesos); sin ciclos de supervisión; nunca queda una empresa sin administrador; al cambiar de rol se cierran las sesiones
- [x] **Acceso de empleados**: dar acceso a quien no tiene cuenta y restablecer contraseña; la temporal se genera en el servidor y llega por correo, nunca se muestra
- [x] **Despliegue**: la API sirve también la aplicación web (un solo sitio IIS, sin CORS); CSP estricta separada para API y web; `web.config` (WebDAV fuera, WebSockets, límites); `scripts/publish.ps1` (prueba, compila y empaqueta)
- [x] **CI en GitLab** (`.gitlab-ci.yml`): compilación con advertencias como error, pruebas con PostgreSQL real y rol sin privilegios, auditoría de vulnerabilidades .NET y npm, paquete en la rama principal
- [x] **Home office y modalidad por día**: cada empleado tiene oficina / casa / libre por día de la semana (o toda la semana con un clic). Su domicilio se marca en el mapa con buscador, pin arrastrable y radio (2–1000 m). En días de casa la geocerca es estricta: fuera del rango aparece un modal y no se registra; en oficina aplica la sede (estricta si la sede lo exige)
- [x] **Intentos rechazados** (fuera de geocerca, sin ubicación, fuera de orden) guardados con distancia e IP; el reporte muestra "Intentos" y permite filtrar por tipo de registro
- [x] **Dispositivos**: por empleado, estado del acceso y equipos desde los que registra (navegador de computadora o celular, sistema, modelo, IP, último uso). "Dar de baja acceso" lo suspende y le avisa por correo; "Activar" genera contraseña nueva y se la envía; "Habilitar acceso" para quien no tiene cuenta
- [x] **Carga masiva de entradas y salidas** (como el sistema anterior): plantilla con validaciones, log de carga, registros almacenados y lista de errores por renglón; todo o nada; recalcula la asistencia de cada día
- [x] **Parámetros**: identidad visual con selector de color premium (área de color, tono, hexadecimal, gotero y recientes), logo que también se vuelve el ícono de la pestaña, días hábiles por política y festivos, y **correos editables** (bienvenida, contraseña restablecida, acceso dado de baja) con vista previa
- [x] **Inicio de sesión con la identidad de Dess-Ti** (azul profundo y azul eléctrico, logo)
- [x] **Indicadores** (gráficas): por empleado, departamento o equipo de supervisor; asistencia, entrada con retardo, entrada con falta, salida temprana, sin salida y sin registro con fila **General** (como el sistema anterior); distribución en dona, comparativo por grupo, tendencia diaria y detalle ordenable. Se calcula en el servidor respetando el alcance (el supervisor solo ve a su equipo)
- [x] **Historial de accesos (bitácora)** `GET /api/access/history` y `/history.xlsx`: registros aceptados e intentos rechazados combinados en la base (UNION ALL parametrizado, filtro explícito por empresa además de la RLS), paginado, filtros por periodo, movimiento, resultado y empleado; cada movimiento con origen, equipo, IP, geocerca, coordenadas y quién lo registró. Alcance: empleado = él mismo, supervisor = su equipo, administrador = todos. Hasta 10 años; Excel hasta 20 000 filas
- [x] Cada registro guarda ahora **su propia IP** y si lo hizo **el propio empleado** o administración / carga masiva (migración `AccessEventAuditTrail`, índice por empresa y fecha)
- [x] Asistencia: **historial completo** (hasta 10 años) para una persona; para varias personas se mantiene el máximo de un año
- [x] **Cumplimiento LFT (reforma de las 40 horas, DOF 1-may-2026)**: por persona y semana (lunes a domingo), tiempo ordinario, horas extra **dobles** y **triples** según los topes de cada año (48/46/44/42/40 h; 9→12 h extra), extra **autorizado vs no autorizado**, descanso o festivo trabajado y hallazgos: más de 12 h diarias, más de 4 h extra por día, extra más de 4 días, rebasar el tope o la jornada legal, menores de 18 con extra y semanas sin descanso
- [x] **Integridad del registro**: firma HMAC-SHA256 de cada registro (la llave `Integrity:Key` no vive en la base), **sello diario encadenado** (SHA-256 con la huella del día anterior) y **trigger** que impide modificar o borrar registros y sellos. Verificación de 90 días en pantalla: detecta alteraciones, borrados e inserciones con fecha pasada
- [x] **Expediente de inspección** (ZIP por persona): asistencia PDF y Excel, bitácora, jornada semanal, incidencias, integridad y manifiesto con SHA-256 de cada archivo. El empleado puede descargar el suyo
- [x] **Incidencias** con aprobación: olvido de checada (agrega el movimiento como corrección, sin tocar los existentes), permiso, vacaciones (saldo según art. 76 LFT, solo días laborales), incapacidad, justificante y autorización de tiempo extra. Aprueba el supervisor directo o un administrador; nadie aprueba las suyas salvo un administrador. Aviso por correo al supervisor y al empleado; estatus **Justificado** en todo el sistema
- [x] **Turnos nocturnos** (p. ej. 22:00–06:00): el día laboral se extiende hasta el mediodía siguiente sin traslapes; aplica en registro, cierre, carga masiva y reportes
- [x] **Rol de turnos**: asignar otra política o descanso por fecha, a varias personas y días de la semana a la vez; recalcula los días pasados
- [x] **Kioscos con QR rotativo** (cada 20 s, HMAC): la tableta se vincula con un enlace de un solo uso; el empleado escanea con su celular y registra con su sesión; la pantalla confirma con nombre de pila
- [x] **Antifraude**: precisión mínima del GPS configurable en zonas estrictas y **equipos autorizados** (el primero se vincula; los demás quedan pendientes de autorizar o bloquear en Dispositivos)
- [x] **Recordatorios**: «no registraste tu entrada» (15 min después de la tolerancia) y **resumen semanal** a jefes; idempotentes, configurables en Parámetros › Seguridad y avisos
- [x] **Prenómina** en Excel por periodo (quincenas): días, retardos, faltas, incidencias, horas dobles y triples
- [x] **Auditoría** visible para el administrador y **verificación en dos pasos** (TOTP + 8 códigos de recuperación de un solo uso)
- [x] **Respaldos**: `scripts/backup.ps1` (pg_dump verificado, SHA-256, rotación y prueba de restauración opcional)
- [ ] Logo oficial de Dess-Ti: copiar el archivo a `web/public/brand/dessti-logo.png` (mientras tanto se muestra el logotipo tipográfico)
- [ ] App móvil nativa (APK/IPA) y registro por equipo local: fase 2
- [ ] Catálogo de actividades del sistema anterior (pendiente revisar cómo se usaba)continúa lo que te quedaste 
- [ ] Registro de pagos recibidos (solo si el cliente lo pide)

## Frontend (`web/`)

- [x] Sesión con token en memoria y renovación automática; cambio de contraseña forzado
- [x] **Olvidé mi contraseña** y **restablecer contraseña** con requisitos en vivo
- [x] Asistencia: descarga de **PDF** y **Excel** desde el servidor con los filtros aplicados
- [x] Empleados: **carga masiva** con arrastrar y soltar, descarga de plantilla y errores por fila
- [x] Políticas: **edición** de políticas existentes
- [x] Empresas: **cambio de nombre**
- [x] **Modo oscuro** claro / oscuro / automático (sigue al sistema), sin destello al cargar, mapa atenuado
- [x] **Mi empresa**: combinaciones sugeridas, selector de color con vista previa en vivo y aviso de contraste; subida de logo con arrastrar y soltar
- [x] Panel con indicador **En vivo** y **actividad en tiempo real**
- [x] Empleados: insignias de rol y de acceso, cambiar rol, dar acceso, restablecer contraseña, asignar supervisor; vista "Mi equipo" para supervisores
- [x] **Experiencia del empleado** con el lenguaje del sistema original: menú **Registro · Hist. accesos · Hist. asistencia**
- [x] Registro: resumen **Tu mes** (puntualidad animada, racha puntual, horas del mes, entrada promedio) con accesos directos a los historiales
- [x] **Hist. accesos**: periodos rápidos (Hoy, 7 días, Este mes, Mes anterior, 3 meses, 12 meses, **Historial completo**, personalizado), tarjetas de resumen, bitácora agrupada por día con hora exacta en la zona de la empresa, chips de contexto y **detalle con mapa** de la ubicación; exportación a Excel
- [x] **Hist. asistencia**: indicadores personales (puntualidad, asistencia, horas, racha, entrada promedio, retardo acumulado), dona de distribución, **calendario mensual** coloreado por estatus, lista paginada y **detalle del día** con sus movimientos
- [x] Pantallas nuevas: **Incidencias** (bandeja por aprobar con insignia en el menú, saldo de vacaciones), **Cumplimiento LFT** (semana por persona, integridad, expediente, prenómina), **Rol de turnos**, **Kioscos** + pantalla de tableta `/kiosco` + `/checar`, **Auditoría**, **Parámetros › Seguridad y avisos**, autorización de equipos, fecha de nacimiento, verificación en dos pasos en el inicio de sesión y en la cuenta
- [ ] Pruebas end-to-end (Playwright) y revisión visual en navegador de las pantallas nuevas

## Configuración por entorno

- `AppUrl:BaseUrl`: dirección pública del frontend; se usa en los enlaces de los correos.
- `Integrity:Key`: **obligatoria en producción** (32 bytes en Base64, por ejemplo `[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))`). En secretos o variables de entorno, nunca en el repositorio. Respáldala aparte y cifrada: sin ella las firmas no se pueden verificar. En desarrollo se deriva de la llave de los tokens.
- `Jobs:RemindersEnabled` / `Jobs:RemindersIntervalMinutes` (5 por defecto): recordatorios por correo.
- Respaldos: programa `scripts/backup.ps1` a diario y copia los archivos a un almacenamiento externo con retención de al menos 2 años (LFT art. 804).
- `Email:*`: con `Enabled=false` (por defecto) los correos solo se registran en el log. En producción: `Host`, `Port`, `Username`, `Password` (en secretos, nunca en el repositorio), `FromEmail`.
- El rol de PostgreSQL de la aplicación **no debe** ser superusuario ni tener `BYPASSRLS`; la prueba de integración lo verifica.
- IIS: instalar la característica **Protocolo WebSocket**; grupo de aplicaciones "Sin código administrado", `AlwaysRunning`, Idle Time-out 0; sitio con precarga habilitada.
- Tiempo real: el token viaja en la cadena de consulta solo en `/hubs` (limitación de WebSocket en navegadores). Excluir el campo `cs-uri-query` de los registros de IIS para no guardarlo.

## Pendiente de tu parte

- Video e issues del cliente para la siguiente ronda.

## Super administrador: centro de mando (nov 2026)

- Nuevos endpoints (solo SuperAdmin): `GET /api/platform/activity` (uso agregado por empresa: registros 24 h / 7 días, sesiones, usuarios con acceso, último registro, último sello), `GET /api/platform/audit?take=` (bitácora de acciones sobre empresas) y `GET /api/platform/health` (base de datos, latencia, migraciones, tablas con RLS forzada, servidor).
- Privacidad: la plataforma solo ve conteos y fechas por empresa; nunca nombres, ubicaciones ni horarios de empleados.
- Pantallas nuevas: Monitoreo (`/plataforma/monitoreo`), Bitácora (`/plataforma/bitacora`, con exportación CSV) y Ajustes (`/plataforma/ajustes`). Panel y Empresas rediseñados con la identidad del inicio de sesión.
- Prueba de integración: `PlatformInsightsTests`.

## Plataforma comercial y colores de Dess-Ti (nov 2026)

- Migración `PlatformCommerce` (aplicada en la base local): columna `tenants.employee_limit`, tablas `tenant_payments` y `announcements`, y trigger `tenant_payments_protect` (los pagos no se borran ni se reescriben; solo se anulan con motivo).
- Pagos recibidos y estado de cuenta: `GET/POST /api/platform/tenants/{id}/payments`, `POST /api/platform/payments/{id}/void`. El saldo respeta cada cambio de esquema de cobro; mientras una empresa está suspendida no se le generan cobros.
- Plan con límite de empleados: `PUT /api/platform/tenants/{id}/plan`. Se aplica al dar de alta, reactivar y en la carga masiva (o caben todos o no se crea ninguno). Bajar el límite no da de baja a nadie.
- Anuncios: `GET/POST /api/platform/announcements`, `POST /api/platform/announcements/{id}/archive`; las empresas los leen en `GET /api/announcements` (solo generales y los dirigidos a ellas, dentro de su vigencia).
- Avisos automáticos: `GET /api/platform/alerts` (saldo pendiente, cobro en 3 días, plan lleno o al 90 %, sin actividad 7 días, sin registros desde el alta, sellos atrasados, migraciones pendientes). Campana del super administrador y sección "Avisos" del panel.
- Colores: el super administrador, el inicio de sesión, los correos, el favicon y los reportes sin marca usan la identidad de Dess-Ti (#1E3A8A / #60A5FA). Las empresas nuevas arrancan con esos colores; las existentes conservan los suyos.
- Pendiente opcional: enviar los avisos por correo al super administrador (resumen diario).

## Resumen diario y estilo tecnológico en toda la suite (nov 2026)

- Resumen diario por correo para los super administradores (`PlatformDigestWorker`): una vez al día, después de `Jobs:PlatformDigestHour` (8 por defecto) en `Jobs:PlatformDigestTimeZone` (America/Mexico_City), con los avisos urgentes y por revisar. Si no hay nada que revisar no se envía. Migración `PlatformDigest` (tabla `platform_digests`, un registro por día: evita duplicados aunque haya varias instancias). Se apaga con `Jobs:PlatformDigestEnabled=false`.
- El encabezado de todas las pantallas (`PageHeader`) es ahora el banner tecnológico; los botones de acción se adaptan solos al fondo oscuro (`.on-dark`).
- Inicio: administrador y supervisor tienen un encabezado con logo de la empresa, saludo, reloj, estado en vivo y resumen del día; el empleado tiene "Mi registro" con el mismo estilo.
- Gráficas: anillos y pistas usan la paleta (ya no se ven blancos en tema oscuro) y el anillo de progreso toma el acento de la empresa con brillo.
- Pendiente de verificar en navegador: el resumen diario no tiene prueba automática de envío (sí la tiene el cálculo de avisos).

## Evidencia de ubicación y mapas (nov 2026)

- Mapas: OpenStreetMap respondía 403 porque el sitio envía `no-referrer`. Las teselas ahora piden solo el origen (`strict-origin-when-cross-origin`, en `web/src/lib/mapTiles.ts`); el resto del sitio sigue sin enviar referencia. Para producción con mucho tráfico conviene un proveedor de teselas propio o contratado (la URL está en ese archivo).
- Migración `AccessZoneEvidence`: cada registro e intento guarda una copia de la zona que aplicaba (tipo, nombre, centro y radio); los intentos guardan además el equipo. Los registros anteriores quedan sin zona (no se modifican). La zona no forma parte de la firma del registro.
- Detalle del movimiento: mapa de evidencia con la zona permitida, el punto desde donde se registró o se intentó (verde/rojo), el halo de precisión del GPS y la línea con la distancia; aviso "Quiso registrar a X m fuera de…".
- Tema oscuro: se aclaran también los textos 900 (verde, rojo, cielo, violeta) y la familia naranja, que quedaban ilegibles.

## Historial de accesos y selectores sin límite de 100 (nov 2026)

- Historial de accesos: dos vistas. "Por persona y día" (hoja): una fila por empleado y día con entrada, comida y salida, tiempo trabajado y un chip de "rechazos / fuera de zona"; sirve para 200+ empleados. "Bitácora": la vista cronológica de siempre. Ambas con paginación, búsqueda en servidor y exportación Excel.
- Hoja agrupada en SQL parametrizado (`ListSheetAsync`): un `GROUP BY` en PostgreSQL; la JS no descarga todos los movimientos.
- Búsqueda en servidor (`SearchIdsAsync`): `ILike` en nombre, número y correo; los comodines del usuario se escapan para que no sean inyecciones SQL.
- `EmployeePicker`: combobox accesible con debounce (300 ms), flechas, Enter y Escape; reemplaza todos los `<select>` que cargaban 100 empleados en Asistencia, Incidencias y Empleados.
- El nombre del supervisor viaja con cada empleado desde el servidor (`ManagerName` en `EmployeeDto`), resuelto con una sola consulta por página.
- El resumen de asistencia incluye `NoSchedule` y `Justified`; el inicio del administrador muestra un aviso cuando hay días sin horario asignado.
- Los nombres de "En turno ahora" vienen del reporte del día (no de la lista de empleados).
- 238 pruebas del backend (125 dominio, 93 aplicación, 20 integración) y 42 del frontend, todos en verde.

## Dashboard del administrador y supervisor (nov 2026)

- Nuevo `GET /api/attendance/team-overview` (solo Manager): hoy (presentes, en turno, rechazados y fuera de zona), pendientes por aprobar, resumen del mes, tendencia de 14 días y alertas (turno largo >10 h sin salida, jornada sin cerrar en los últimos 7 días, registros sin horario). Respeta el alcance: el supervisor solo ve a su equipo. Prueba: `Resumen_del_equipo_cuenta_presentes_en_turno_y_respeta_el_alcance`.
- `TeamDashboard.tsx` reemplaza al inicio anterior: encabezado con logo/saludo/estado en vivo, 4 indicadores de hoy, avisos accionables (rechazados, fuera de zona, por aprobar, sin horario), KPIs con variación contra el mes pasado, asistencia y distribución, tendencia de puntualidad, horas de llegada (hora pico), ranking de más puntuales, quiénes requieren atención, alertas, puntualidad por departamento y por día de la semana, y quién está en turno.
- Los cálculos de análisis viven en `web/src/lib/teamStats.ts` con 9 pruebas (puntualidad, ranking con mínimo de días, departamentos con "Sin departamento", entradas por hora en la zona de la empresa, día de la semana sin depender de la zona del navegador, variación vs. periodo anterior).
- El reporte de asistencia ahora trae `department` por día.
- Verificado: API 0 advertencias; 239 pruebas del backend (125 + 94 + 20) y 51 del frontend en verde. Sin revisar en navegador.

## Revisión punta a punta (pre-IIS)

- 404 en `GET /api/attendance/team-overview`: la ruta existe; era un proceso de API antiguo. Reiniciar con `dotnet run`.
- `TeamDashboard` ya no cae completo si falla una petición: muestra aviso ámbar con "Reintentar" y el resto del panel sigue funcionando.
- Auditoría de rutas front/back: 0 huecos reales.
- Auditoría de tema oscuro: 0 clases problemáticas (se añadieron remapeos de orange, teal, rose e indigo).
- Auditoría de hardcodes: solo el default `AppUrl:BaseUrl`; ahora `Program.cs` falla al arrancar fuera de Development si no es https absoluta ni loopback.
- `VacationCard` muestra error con reintento en lugar de desaparecer.
- README: sección "Producción (IIS)" reescrita.
- Verificado: 239 pruebas backend y 51 frontend en verde. Falta validación manual en navegador.

## Simulación previa a IIS

- `scripts\simular-datos.ps1` + `Api\Simulation\SimulationRunner.cs` (se invoca con `dotnet run -- simular`): base aparte `dessti_simulacion`, 100-150 empleados, 4 meses, horarios variados, firma, cierre diario, sellos y verificación; pruebas de manipulación (modificar, borrar, insertar con fecha pasada) en transacciones que se revierten.
- Hallazgo: en desarrollo, sin `Jwt:SigningKey` / `Integrity:Key` en los secretos, la llave de firma se regenera en cada arranque y los registros firmados antes dejan de verificar. El script crea ambas llaves estables en los secretos. En IIS `Integrity__Key` es obligatoria y NO debe perderse.
- Pendiente tras la simulación: puerto 8011 en IIS (sitio, enlace https, `AppUrl__BaseUrl` con ese puerto).

## Foto de perfil del empleado

- Backend: tabla `employee_photos` (con RLS, 17 tablas protegidas), `Employee.PhotoUpdatedAtUtc` como versión, `IImageProcessor` (SkiaSharp: valida por firma, decodifica, respeta EXIF, recorta a 512 px, JPEG sin metadatos), endpoints `GET/PUT/DELETE /api/employees/{id}/photo`. Permisos: administrador cualquiera; empleado/supervisor solo la suya; lectura según el alcance (supervisor ve a su equipo).
- Frontend: `EmployeeAvatar`, `PhotoEditorModal` (arrastrar, zoom, cámara), `EmployeeProfileModal` (ficha), menú de cuenta "Mi foto de perfil".
- Migración `EmployeePhotos`: se aplica al arrancar la API en desarrollo; en IIS va en el script idempotente.
- Límite de subida 5 MB (IIS permite 6 MB en `web.config`).
- También: `ErrorBoundary` (adiós pantalla en blanco) y corrección del cierre de modales anidados en Asistencia.
