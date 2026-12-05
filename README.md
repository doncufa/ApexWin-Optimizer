# ApexWin Optimizer & Launcher

Suite portátil todo-en-uno para Windows 10 y Windows 11 escrita en un único archivo C# (`ApexWin.cs`, compatible con `.NET Framework 4.x` nativo sin dependencias externas).

**Filosofía (v1.7.0):** solo se incluyen ajustes con un efecto real y medible. Todo lo que era placebo o que podía empeorar el rendimiento en algunos equipos fue retirado. Cada ajuste explica en su tooltip qué hace realmente y cuál es su contra.

> **ApexWin no mide FPS.** Para medir el rendimiento antes y después de un cambio, usa **CapFrameX** o **PresentMon** dentro del propio juego.

## Pestañas

| Pestaña | Función |
|---|---|
| **1 · Optimización Base** | 12 ajustes reversibles con punto de restauración previo y **Panel de cambios**. |
| **2 · Lanzador One-Shot** | Cierra apps y juegos en segundo plano, pausa Wallpaper Engine y abre el juego. |
| **3 · Mantenimiento** | Limpieza diaria/mensual, caché de Delivery Optimization, limpieza de componentes (DISM), TRIM y programas de inicio. |
| **4 · Auditoría HW** | Cuellos de botella de configuración: RAM, monitor, plan de energía, HAGS y HVCI (solo lectura). |
| **5 · Diagnóstico** | Eventos críticos, dispositivos con error, salud de discos, driver de video y seguridad de plataforma (solo lectura). |
| **6 · Seguridad** | Revisión de puntos de persistencia y configuraciones alteradas (solo lectura). |

### 1. Optimización Base (100 % reversible)
- **Punto de restauración + backup del registro** obligatorio antes de aplicar cambios (`%AppData%\ApexWin\Backups`).
- **Indicador de estado en vivo** (`[✔ Aplicado]` / `[Pendiente]` / `[BLOQUEADO]`) por cada ajuste. Los ajustes ya aplicados se desmarcan solos.
- **Protección inteligente**: bloquea automáticamente los ajustes que no corresponden en notebooks con batería y en sistemas modificados (AtlasOS, ReviOS, WinterOS, ISOs recortadas).
- **No toca** Windows Defender, TPM, VBS, Core Isolation ni mitigaciones de CPU, por lo que no rompe anticheats como Riot Vanguard o EA Anticheat.
- **Ajustes incluidos** (los marcados como *Opcional* vienen desmarcados):
  1. Telemetría y tareas de diagnóstico (privacidad y menos tareas en segundo plano; no sube FPS).
  2. Xbox Game Bar, Game DVR y grabación en segundo plano.
  3. Widgets, Copilot, Bing en Inicio y sugerencias/anuncios.
  4. *Opcional:* efectos visuales para rendimiento (mantiene ClearType y miniaturas).
  5. Delivery Optimization P2P desactivado (`DODownloadMode = 0`).
  6. *Opcional:* apps de la Store en segundo plano.
  7. *Opcional:* mouse sin aceleración (requiere cerrar sesión).
  8. *Opcional:* Power Throttling (solo PC de escritorio; útil en CPUs híbridas).
  9. *Opcional:* hibernación e Inicio rápido.
  10. Chrome / Edge / Brave sin modo en segundo plano (directivas).
  11. No instalar drivers automáticamente desde Windows Update (`ExcludeWUDriversInQualityUpdate = 1`).
  12. *Opcional:* suspensión selectiva USB desactivada en el plan activo (solo PC de escritorio).
- **Panel de cambios**: muestra cada cambio registrado en `revert.journal` (valor anterior, valor actual y estado), permite revertir una línea o un ajuste completo y exportar a CSV. **Revertir Cambios** deshace todo.
- **Ajustes de versiones anteriores**: los ajustes retirados en v1.7.0 (servicios a Manual, Modo de juego/MMCSS, Ultimate Performance, `Win32PrioritySeparation`, HAGS forzado, aceleración GPU de Steam, MPO, ASPM de PCIe) ya no se ofrecen. Si los aplicaste con una versión anterior, siguen apareciendo en el **Panel de cambios** y se pueden revertir desde ahí o con **Revertir Cambios**.
- **Directivas de navegador**: los ajustes de Chrome / Edge / Brave se aplican como directivas, por lo que esos navegadores pueden mostrar *"Administrado por tu organización"*. Es normal y desaparece al revertir el ajuste.

### 2. Lanzador One-Shot
- Escanea automáticamente juegos de **Steam, Epic Games, Riot Games, EA App, Ubisoft Connect, Battle.net, GOG Galaxy** y ejecutables agregados manualmente.
- Lista Blanca configurable de 100+ procesos (+ procesos personalizados).
- **Cerrar apps y Jugar**: cierra los procesos y otros juegos en segundo plano (libera CPU, RAM y GPU), pausa **Wallpaper Engine** (`-control pause`) si está en la Lista Blanca, abre el juego y ApexWin se cierra solo. También puede crear accesos directos en el Escritorio (`/playcfg`).

### 3. Mantenimiento Seguro
- **Limpieza Diaria**: cierra los procesos que bloquean cachés y limpia temporales, dumps, WER, logs > 7 días y `SoftwareDistribution\Download`.
- **Limpieza Mensual**: lo anterior más la caché web de Steam/Discord (protegiendo cookies, sesiones, `userdata` y `cfg`) y la **caché de Delivery Optimization** (con el cmdlet oficial `Delete-DeliveryOptimizationCache`; si falla, no se borra nada a mano).
- Manuales: vaciar la papelera y test de ping (solo diagnóstico).
- **Limpieza de componentes (DISM)**: `DISM /Online /Cleanup-Image /StartComponentCleanup`, con confirmación, salida en vivo y botón **Detener**. Si se detiene, queda incompleta pero se puede repetir sin problema.
- **Chequear TRIM SSD** (solo lectura vía `fsutil`).
- **Gestor de Programas de Inicio** compatible con el Administrador de tareas de Windows (`StartupApproved`), 100 % reversible.

### 4. Auditoría de Hardware (solo lectura)
- Memoria RAM en **Single Channel** y frecuencia configurada frente a la nominal (posible **XMP / DOCP / EXPO** desactivado o limitado por la placa).
- **Tasa de refresco (Hz)** del monitor principal.
- Plan de energía **Economizador** activo.
- **HAGS** (programación de GPU acelerada por hardware): muestra el estado y aconseja según tu GPU. Conviene activarlo si usas DLSS Frame Generation en una NVIDIA RTX 40 o posterior; en las demás GPU, mejor dejar que Windows decida. ApexWin no lo modifica.
- Estado de **Integridad de Memoria (HVCI / VBS)**.

### 5. Diagnóstico (solo lectura)
- Eventos de los últimos 30 días: apagados inesperados, WHEA, reinicios del driver de GPU, pantallazos azules y errores de disco.
- Dispositivos con error en el Administrador de dispositivos.
- Salud de discos (estado, desgaste, temperatura, errores) y espacio libre en C:.
- Antigüedad del driver de video.
- Secure Boot, TPM 2.0, Microsoft Defender y firewall.
- Botones opcionales y cancelables: `DISM /CheckHealth`, `sfc /verifyonly` y `chkdsk C: /scan` (verifican sin reparar).

### 6. Seguridad (solo lectura)
- Entradas de inicio `Run` / `RunOnce` que apuntan a carpetas inusuales o ejecutan scripts.
- `Winlogon` (Shell / Userinit), *Image File Execution Options* (`Debugger`) y `AppInit_DLLs`.
- Exclusiones de Microsoft Defender demasiado amplias o en carpetas de usuario.
- Archivo `hosts` que bloquea o redirige dominios de Microsoft, juegos o antivirus.
- No cambia nada: indica qué revisar y cómo.

### Actualizaciones automáticas (GitHub Releases)
- Al iniciar, ApexWin consulta el último release en GitHub (`doncufa/ApexWin-Optimizer`).
- Si hay una versión más nueva, muestra el botón **⬇ Actualizar** en la cabecera.
- **Seguridad**: solo acepta descargas por `https://` desde `github.com` o `objects.githubusercontent.com` y verifica obligatoriamente el **hash SHA256** contra un archivo `.sha256` publicado en el mismo release antes de reemplazar `ApexWin.exe`. Si falta el `.sha256` o no coincide, la actualización se aborta automáticamente.

## Compilación desde el código fuente
Ejecuta `Compilar_ApexWin.bat` en Windows (usa PowerShell y .NET Framework integrados en el sistema, sin necesidad de instalar Visual Studio). Cierra ApexWin antes de compilar: si `ApexWin.exe` está abierto, no se puede sobrescribir.

## Notas importantes
- **Falsos positivos de Windows Defender / SmartScreen / Smart App Control**: `ApexWin.exe` se compila sin firma digital comercial, solicita permisos de Administrador (`requireAdministrator` en `ApexWin.manifest`) y modifica claves del Registro de Windows. Por ello SmartScreen, Smart App Control o algunos antivirus pueden mostrar una advertencia o bloquearlo. Puedes revisar todo el código en `ApexWin.cs` y compilarlo tú mismo con `Compilar_ApexWin.bat`.
- **Cuentas de usuario (`HKCU`)**: Al ejecutarse con privilegios de Administrador, los ajustes por usuario (`HKCU`, como mouse, efectos visuales y Game Bar) se aplican sobre el perfil de la cuenta administradora que lanza el programa. Si usas Windows con una cuenta estándar separada de la cuenta admin, tenlo en cuenta.
