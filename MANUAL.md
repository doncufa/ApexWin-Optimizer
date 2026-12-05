# Manual de uso — ApexWin Optimizer & Launcher v1.7.0

Este manual explica qué hace cada botón y cada opción, y cuándo conviene usarlos.

## Antes de empezar
- **Ejecuta ApexWin como Administrador.** Si no lo es, la cabecera muestra el botón rojo **"✖ Sin Admin — Reiniciar como Admin"**: púlsalo.
- **ApexWin no mide FPS ni promete FPS mágicos.** Corrige configuraciones que sí afectan (procesos de fondo, grabación en segundo plano, RAM o monitor mal configurados) y te muestra problemas. Para medir el rendimiento, usa **CapFrameX** o **PresentMon** en el propio juego, antes y después de un cambio.
- **Todo lo que modifica se puede deshacer.** Las pestañas 4, 5 y 6 son de solo lectura: no cambian nada.
- **⬇ Actualizar** (arriba a la derecha) aparece solo si hay una versión nueva. Descarga desde GitHub y verifica el SHA256 antes de reemplazar el programa.

---

## 1 · Optimización Base
Ajustes de Windows reversibles. Cada uno muestra su estado:
- **[✔ Aplicado]**: ya está activo; viene desmarcado para que no se aplique dos veces.
- **[Pendiente]**: todavía no se aplicó.
- **[BLOQUEADO]**: no corresponde en tu equipo (por ejemplo, en una notebook o en un Windows modificado como AtlasOS o ReviOS). No se puede marcar.

Pasa el mouse sobre cada ajuste para ver **qué hace realmente y cuál es su contra**.

### Botones
| Botón | Qué hace |
|---|---|
| **Crear Punto de Restauración** | Crea un punto de restauración de Windows y un backup del registro. Es obligatorio: hasta que no lo hagas, **Aplicar** queda deshabilitado. |
| **Aplicar seleccionados** | Aplica los ajustes marcados y guarda cada cambio en el diario de reversión. |
| **Revertir Cambios** | Deshace **todos** los cambios hechos por ApexWin, incluidos los de versiones anteriores. |
| **Marcar / desmarcar todo** | Marca o desmarca todos los ajustes disponibles. |
| **Panel de cambios** | Abre la lista detallada de cada cambio (ver abajo). |

### Los 12 ajustes
| # | Ajuste | Qué consigues | Contra |
|---|---|---|---|
| 2 | Telemetría y tareas de diagnóstico | Más privacidad y menos tareas en segundo plano. | Ninguna práctica. No sube FPS. |
| 3 | Xbox Game Bar y Game DVR | Apaga la grabación en segundo plano, que sí usa GPU y disco mientras juegas. | Pierdes la Game Bar (Win+G) y sus capturas. |
| 4 | Widgets, Copilot, Bing y anuncios | Menos procesos y nada de publicidad ni búsquedas web en Inicio. | Desaparecen esas funciones. |
| 5 | *(Opcional)* Efectos visuales | Interfaz más ágil y algo menos de uso de GPU en el escritorio. | Windows se ve más simple. No sube FPS en juegos. |
| 6 | Delivery Optimization P2P | Windows deja de subir actualizaciones a otros equipos usando tu conexión (evita picos de ping). | Ninguna: las actualizaciones bajan igual desde Microsoft. |
| 7 | *(Opcional)* Apps de la Store en segundo plano | Menos procesos y algo menos de RAM y CPU en reposo. | Esas apps no notifican ni sincronizan hasta que las abres. |
| 8 | *(Opcional)* Mouse sin aceleración | Movimiento 1:1, útil para apuntar. Requiere cerrar sesión. | El cursor se siente distinto al principio. |
| 9 | *(Opcional)* Power Throttling | En CPUs híbridas (Intel 12.ª gen o posterior), Windows no frena los programas de fondo. | Más consumo y temperatura. Solo PC de escritorio. |
| 10 | *(Opcional)* Hibernación e Inicio rápido | Libera varios GB (hiberfil.sys) y evita arrastrar fallos de drivers entre reinicios. | El arranque en frío puede tardar unos segundos más. |
| 11 | Chrome / Edge / Brave en segundo plano | Los navegadores dejan de consumir RAM y CPU después de cerrarlos. | Muestran *"Administrado por tu organización"* (es normal). |
| 12 | Drivers desde Windows Update | Windows Update deja de reemplazar tus drivers de GPU o chipset por versiones genéricas. | Actualiza los drivers desde la web del fabricante. |
| 13 | *(Opcional)* Suspensión selectiva USB | Corrige cortes o demoras de mouse, teclado, auriculares e interfaces de audio USB. | Algo más de consumo en reposo. Solo PC de escritorio. |

### Panel de cambios
Lista cada cambio registrado con su **valor anterior**, **valor actual** y **estado**:
- **Aplicado**: el cambio sigue activo.
- **Revertido por Windows**: Windows u otro programa ya lo cambió.
- **No existe**: el valor o la clave ya no está.

| Botón | Qué hace |
|---|---|
| **Revertir línea** | Deshace solo el cambio seleccionado. |
| **Revertir tweak completo** | Deshace todos los cambios del ajuste al que pertenece la línea. |
| **Exportar CSV** | Guarda la lista en un archivo para revisarla o compartirla. |
| **Actualizar** | Vuelve a leer el estado actual. |

> **¿Usaste una versión anterior?** Los ajustes que se retiraron en v1.7.0 (servicios a Manual, Modo de juego/MMCSS, Ultimate Performance, Win32PrioritySeparation, HAGS forzado, aceleración GPU de Steam, MPO, ASPM de PCIe) ya no se ofrecen. Si los habías aplicado, siguen en este panel y puedes revertirlos desde aquí o con **Revertir Cambios**.

---

## 2 · Lanzador One-Shot
Prepara la PC justo antes de jugar y abre el juego.

1. Pulsa **Escanear** para detectar juegos de Steam, Epic, Riot, EA, Ubisoft, Battle.net y GOG. Con **+ Agregar .exe** puedes añadir cualquier juego a mano; **Quitar manual** borra uno agregado así.
2. Revisa la **Lista Blanca**, con más de 100 procesos. **Tildado** significa que se conserva abierto; **destildado**, que se cierra al jugar. Por ejemplo, tilda Discord si lo usas para hablar. Con **+ Añadir** sumas un proceso propio y con **Quitar** lo borras.
3. Elige un juego y pulsa **▶ Cerrar apps y Jugar**. ApexWin:
   - cierra apps y otros juegos en segundo plano (libera CPU, RAM y GPU);
   - pausa **Wallpaper Engine** si lo dejaste tildado en la Lista Blanca (si no, se cierra);
   - abre el juego y se cierra solo.

**Crear Acceso Directo** pone en el Escritorio un ícono que hace todo lo anterior con doble clic, sin abrir la interfaz.

> Guarda tu trabajo antes: los navegadores y las apps abiertas se cierran.

---

## 3 · Mantenimiento
Limpieza de archivos que Windows y las apps regeneran solos. No toca servicios, registro, planes de energía ni mitigaciones.

### Casillas
| # | Qué limpia | Diaria | Mensual |
|---|---|---|---|
| 1 | Cierra Steam, Discord, navegadores y G HUB para liberar sus cachés | ✔ | ✔ |
| 2 | Temporales, volcados de errores, informes WER, logs de más de 7 días y descargas viejas de Windows Update | ✔ | ✔ |
| 3 | Caché web de Steam y Discord (no toca sesiones, cookies, `userdata` ni `cfg`) | | ✔ |
| 4 | Caché de Delivery Optimization (copias de actualizaciones ya instaladas) | | ✔ |
| 5 | Vaciar la Papelera de reciclaje | | |
| 6 | Test de ping a 1.1.1.1 (solo muestra tu latencia) | | |

La 5 y la 6 se usan solo a mano, con **Ejecutar marcadas**.

**Relanzar las aplicaciones cerradas al terminar** vuelve a abrir lo que se cerró en el paso 1.

### Botones
| Botón | Qué hace | Cuándo usarlo |
|---|---|---|
| **Limpieza Diaria** | Casillas 1 y 2. | Cuando quieras; es rápida. |
| **Limpieza Mensual** | Casillas 1 a 4. | Una vez al mes. |
| **Ejecutar marcadas** | Solo lo que marcaste a mano. | Para algo puntual, como la Papelera o el ping. |
| **Chequear TRIM SSD** | Muestra si TRIM está activo (solo lectura). | Si tienes SSD y quieres confirmarlo. |
| **Programas de Inicio** | Lista lo que arranca con Windows; puedes activarlo o desactivarlo. Es reversible y compatible con el Administrador de tareas. | Si Windows tarda en arrancar. |
| **Limpieza de componentes (DISM)** | Borra versiones viejas de componentes que Windows Update ya reemplazó. Puede liberar varios GB. | Cada algunos meses, o si C: está lleno. |
| **Detener** | Corta DISM. La limpieza queda incompleta, pero puedes repetirla sin problema. | Si necesitas parar. |

> **DISM** puede tardar varios minutos y quedarse un rato en el mismo porcentaje: es normal. Después de usarlo no se pueden desinstalar las actualizaciones ya instaladas.

---

## 4 · Auditoría HW (solo lectura)
Detecta configuraciones que sí limitan el rendimiento. Se analiza al abrir la pestaña; **Volver a analizar Hardware** repite el análisis.

| Ítem | Qué revisa | Qué hacer si avisa |
|---|---|---|
| **RAM** | Si hay un solo módulo (Single Channel) y si la frecuencia configurada es menor que la nominal. | Activa XMP / DOCP / EXPO en la BIOS, o usa dos módulos. |
| **Monitor** | Si la pantalla está a 60 Hz. | Configuración > Pantalla > Pantalla avanzada: sube los Hz al máximo. |
| **Plan de energía** | Si está activo el Economizador. | Cambia a Equilibrado o Alto rendimiento. |
| **HAGS** | Si la programación de GPU acelerada por hardware está activa, y qué conviene según tu GPU. | Actívala solo si usas DLSS Frame Generation en una NVIDIA RTX 40 o posterior. Si no, deja que Windows decida. |
| **HVCI** | Si está activa la Integridad de memoria. | Es informativo: desactivarla reduce la seguridad y algunos anticheats la requieren. |

---

## 5 · Diagnóstico (solo lectura)
Busca señales de fallas de hardware o de sistema. Se analiza al abrir la pestaña; **Re-analizar** repite y **Detener** corta el análisis.

- **Eventos de los últimos 30 días**: apagados inesperados, errores de hardware (WHEA), reinicios del driver de GPU, pantallazos azules y errores de disco.
- **Dispositivos con error** en el Administrador de dispositivos, con el significado del código.
- **Salud de discos**: estado, desgaste, temperatura y errores. También avisa si C: tiene menos del 15 % libre.
- **Driver de video**: avisa si tiene más de 6 meses o si es el genérico de Microsoft.
- **Seguridad de plataforma**: Secure Boot, TPM 2.0, Defender y firewall.

### Botones de verificación (opcionales, no reparan nada)
| Botón | Qué hace |
|---|---|
| **DISM CheckHealth** | Revisa si la imagen de Windows está marcada como dañada. Es rápido. |
| **SFC /verifyonly** | Verifica los archivos del sistema sin modificarlos. |
| **CHKDSK /scan** | Revisa el sistema de archivos de C: en línea, sin reiniciar. |

Todos piden confirmación y se pueden cortar con **Detener**.

---

## 6 · Seguridad (solo lectura)
Revisa lugares que el malware suele modificar. Clasifica cada hallazgo como **OK**, **inusual (revísalo)** o **sospechoso**, y dice qué hacer. No cambia nada.

- **Inicio automático (Run / RunOnce)**: programas que arrancan desde carpetas raras (Temp, AppData, Descargas, Public) o que ejecutan scripts.
- **Winlogon**: que el escritorio (Shell) y el inicio de sesión (Userinit) sean los de Windows.
- **Image File Execution Options**: programas redirigidos a otro ejecutable. Process Explorer y System Informer se marcan como normales.
- **AppInit_DLLs**: DLLs que se inyectan en todos los programas.
- **Exclusiones de Defender**: carpetas o extensiones excluidas del antivirus que son demasiado amplias o están en carpetas de usuario.
- **Archivo hosts**: bloqueos o redirecciones de Windows Update, juegos o antivirus.

Que algo salga "inusual" no significa que sea malware: muchos programas legítimos usan esos lugares. Si no reconoces una entrada, búscala por su nombre o escanéala con tu antivirus.

---

## Preguntas frecuentes
**¿Windows dice "Administrado por tu organización"?** Lo causa el ajuste 11 (navegadores) o el 12 (drivers), porque se aplican como directivas. Es normal y desaparece al revertirlos.

**¿Algo empeoró después de aplicar un ajuste?** Abre el **Panel de cambios** y revierte ese ajuste, o usa **Revertir Cambios**. Como último recurso, usa el punto de restauración que se creó antes.

**¿SmartScreen, Smart App Control o el antivirus bloquean ApexWin?** El ejecutable no tiene firma digital comercial y pide permisos de Administrador. El código completo está en `ApexWin.cs` y puedes compilarlo tú mismo con `Compilar_ApexWin.bat`.

**¿Los ajustes se aplican a todas las cuentas?** Los de usuario (mouse, efectos visuales, Game Bar) se aplican a la cuenta que abrió ApexWin como Administrador.
