# ApexWin Optimizer & Launcher

Suite portátil todo-en-uno para Windows 10 y Windows 11 escrita en un único archivo C# (`ApexWin.cs`, compatible con `.NET Framework 4.x` nativo sin dependencias externas).

## Funciones principales

### 1. Optimización Base (100 % reversible)
- **Punto de restauración + backup del registro** obligatorio antes de aplicar cambios (`%AppData%\ApexWin\Backups`).
- **Indicador de estado en vivo** (`[✔ Aplicado]` / `[Pendiente]` / `[BLOQUEADO]`) por cada ajuste.
- **Protección inteligente**: bloquea automáticamente ajustes peligrosos o redundantes en notebooks con batería y en sistemas modificados (AtlasOS, ReviOS, WinterOS, ISOs recortadas).
- **No toca** Windows Defender, TPM, VBS, Core Isolation ni mitigaciones de CPU, por lo que no rompe anticheats como Riot Vanguard o EA Anticheat.
- **Reversión total** mediante registro transaccional (`revert.journal`).
- **Ajustes incluidos**:
  - Telemetría y tareas de diagnóstico.
  - Xbox Game Bar y Game DVR.
  - Widgets, Copilot, Bing en Inicio y sugerencias/anuncios.
  - Servicios no esenciales a modo Manual.
  - Efectos visuales orientados a rendimiento (manteniendo ClearType y miniaturas).
  - Modo de Juego nativo + `NetworkThrottlingIndex` + prioridad MMCSS (`Tasks\Games`).
  - Desactivar Delivery Optimization P2P (`DODownloadMode = 0`).
  - Desactivar modo segundo plano en Chrome / Edge / Brave (directivas).
  - Desactivar aceleración GPU web en Steam (`HKCU\Software\Valve\Steam`).
  - Opcionales (desmarcados por defecto): Apps en segundo plano, Mouse sin aceleración (requiere cerrar sesión), Power Throttling, Ultimate Performance, Hibernación / Inicio rápido, `Win32PrioritySeparation = 0x26`, HAGS y MPO (`Dwm\OverlayTestMode = 5`).

### 2. Lanzador One-Shot
- Escanea automáticamente juegos de **Steam, Epic Games, Riot Games, EA App, Ubisoft Connect, Battle.net, GOG Galaxy** y ejecutables agregados manualmente.
- Lista Blanca configurable de 100+ procesos (+ procesos personalizados).
- Pausa automáticamente **Wallpaper Engine** (`-control pause`) si está en la Lista Blanca.
- Cierra procesos en segundo plano, vacía `%TEMP%`, purga la *Standby List* de RAM y vacía la caché DNS antes de abrir el juego, o crea accesos directos directos en el Escritorio (`/playcfg`).

### 3. Mantenimiento Seguro
- Limpieza diaria/mensual de temporales, dumps, WER, logs > 7 días, `SoftwareDistribution\Download`, caché de shaders (D3DSCache, AMD, NVIDIA, Intel) y caché web de Steam/Discord (protegiendo cookies, sesiones, `userdata` y `cfg`).
- Purga de Standby List, vaciado de papelera y flush DNS/ARP + test de ping.
- **Chequear TRIM SSD** (solo lectura vía `fsutil`).
- **Gestor de Programas de Inicio** compatible con el Administrador de tareas de Windows (`StartupApproved`), 100 % reversible.

### 4. Mini-Test 2D / Frametime
- Prueba rápida de CPU multi-núcleo y estrés 2D de frametime con métricas de **FPS promedio**, **1% Low (P1)**, **CPU Score**, procesos activos y RAM disponible.
- Guarda la línea base *ANTES* en disco para sobrevivir reinicios y permite exportar los resultados a **CSV**.
- *Nota*: este test mide rendimiento de CPU y GDI+ 2D, no renderizado 3D de GPU. Para validar cambios gráficos (como HAGS) en juegos reales, utiliza herramientas como CapFrameX o PresentMon.

### 5. Auditoría de Hardware (`5 · Auditoría HW`)
- Diagnóstico físico y de sistema de solo lectura para detectar cuellos de botella comunes:
  - Memoria RAM en **Single Channel** vs multi-módulo.
  - Frecuencia de RAM en base JEDEC (posible **XMP / DOCP** desactivado).
  - **Tasa de refresco (Hz)** del monitor principal configurada a 60 Hz.
  - Plan de energía **Economizador** activo.
  - Estado de **Integridad de Memoria (HVCI / VBS)**.

### Actualizaciones automáticas (GitHub Releases)
- Al iniciar, ApexWin consulta el último release en GitHub (`doncufa/ApexWin-Optimizer`).
- Si hay una versión más nueva, muestra el botón **⬇ Actualizar** en la cabecera.
- **Seguridad**: solo acepta descargas por `https://` desde `github.com` o `objects.githubusercontent.com` y verifica obligatoriamente el **hash SHA256** contra un archivo `.sha256` publicado en el mismo release antes de reemplazar `ApexWin.exe`. Si falta el `.sha256` o no coincide, la actualización se aborta automáticamente.

## Compilación desde el código fuente
Ejecuta `Compilar_ApexWin.bat` en Windows (usa PowerShell y .NET Framework integrados en el sistema, sin necesidad de instalar Visual Studio).

## Notas importantes
- **Falsos positivos de Windows Defender / SmartScreen**: `ApexWin.exe` se compila sin firma digital comercial, solicita permisos de Administrador (`requireAdministrator` en `ApexWin.manifest`) y modifica claves del Registro de Windows. Por ello Windows SmartScreen o algunos antivirus pueden mostrar una advertencia. Puedes revisar todo el código en `ApexWin.cs` y compilarlo tú mismo con `Compilar_ApexWin.bat`.
- **Cuentas de usuario (`HKCU`)**: Al ejecutarse con privilegios de Administrador, los ajustes por usuario (`HKCU`, como mouse, efectos visuales y Game Bar) se aplican sobre el perfil de la cuenta administradora que lanza el programa. Si usas Windows con una cuenta estándar separada de la cuenta admin, tenlo en cuenta.
