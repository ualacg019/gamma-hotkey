# AGENTS.md

## Propósito y stack
Aplicación de escritorio Windows 10/11 (x64) ligera y portable para ajustar la rampa de gamma (junto con brillo y contraste) por perfil mediante atajos globales (*global hotkeys*), con operación desde ventana principal y bandeja del sistema (*system tray*). Orientada principalmente a pantallas SDR y juegos con escenas oscuras.
- **Stack principal:** C# (`LangVersion = latest`, `Nullable = enable`, `ImplicitUsings = enable`) sobre **.NET 9** (`net9.0-windows`, SDK fijado en `global.json` en `9.0.300` con `rollForward: latestFeature`). Cero dependencias NuGet de terceros en el proyecto principal (`GammaHotkey.csproj`).
- **UI y bandeja:** WPF (`UseWPF = true`) para la ventana principal (`MainWindow.xaml`, fuente incrustada `Silkscreen-Bold.ttf`) combinado con Windows Forms (`UseWindowsForms = true`) únicamente para `NotifyIcon` / `ContextMenuStrip`, `Screen.AllScreens` y `Application.ExecutablePath`.
- **Interop nativo Win32 (`NativeMethods.cs`):** P/Invoke directo sobre `gdi32.dll` (`CreateDCW`, `DeleteDC`, `GetDeviceGammaRamp`, `SetDeviceGammaRamp`), `user32.dll` (`QueryDisplayConfig`, `DisplayConfigGetDeviceInfo`, `RegisterHotKey`, `UnregisterHotKey`, `ToUnicodeEx`) y `dwmapi.dll` (`DwmSetWindowAttribute`).
- **Testing y análisis:** `xUnit v3` (`xunit.v3` 4.0.1, `OutputType = Exe`), `coverlet.collector`, `AnalysisLevel = latest-recommended`, `EnforceCodeStyleInBuild = true` y `TreatWarningsAsErrors = true` en `Release` (`Directory.Build.props`).
- **Empaquetado:** binario único autocontenido (`SelfContained`, `PublishSingleFile`, compresión habilitada, `win-x64`) en `GammaHotkey/Properties/PublishProfiles/win-x64.pubxml`, sin instalador ni elevación (`asInvoker` en `app.manifest`).

## Comandos verificados
Definidos en `.github/workflows/ci.yml`, `.github/workflows/release.yml`, `.github/CONTRIBUTING.md` y `README.md` (requieren .NET 9 SDK según `global.json`):
- **Compilar en Release (warnings = errores):** `dotnet build GammaHotkey.sln -c Release`
- **Compilar en Debug (habilita `Debug: throw` en el menú de bandeja):** `dotnet build GammaHotkey.sln -c Debug`
- **Ejecutar toda la suite de tests unitarios:** `dotnet test GammaHotkey.sln -c Release` (o `--no-build` tras compilar)
- **Ejecutar un solo test:** `dotnet test GammaHotkey.sln -c Release --filter "FullyQualifiedName~NombreDelTest"`
- **Tests con cobertura (mismo comando que CI):** `dotnet test GammaHotkey.sln -c Release --no-build --logger trx --collect:"XPlat Code Coverage"`
- **Verificar formato y estilo (CI obligatorio):** `dotnet format GammaHotkey.sln --verify-no-changes`
- **Formatear automáticamente:** `dotnet format GammaHotkey.sln`
- **Publicar ejecutable portable `win-x64`:** `dotnet publish GammaHotkey/GammaHotkey.csproj -c Release -p:PublishProfile=win-x64` (salida en `GammaHotkey/bin/publish/win-x64/GammaHotkey.exe`)

## Mapa de arquitectura
- `GammaHotkey/Program.cs`: punto de entrada `[STAThread]`, mutex de instancia única por usuario (`Local\GammaHotkey-<SID>`), ciclo WPF y manejadores globales de fallo y cierre de sesión (`UnhandledException`, `DispatcherUnhandledException`, `UnobservedTaskException`, `SessionEnding`) con restauración de emergencia.
- `GammaHotkey/GammaRamp.cs`: modelo inmutable de rampa GDI (768 `ushort`, 3 canales × 256), validación de seguridad y monotonicidad (`IsSafe()`), transformación gamma → contraste → brillo (`Adjust(Adjustment)`), comparación tolerante (`ReadbackTolerance = 1024`) y `readonly record struct Adjustment`.
- `GammaHotkey/GammaProfile.cs`: modelo de perfil (`Name`, `Gamma`, `Brightness`, `Contrast`, `Hotkey`, `Displays`), validación de rangos (`0.5–4.0`, `-0.5–0.5`, `0.5–1.5`), parseo decimal en pasos de `0.01` (`TryParseValue`) y resolución de pantallas objetivo (`Targets(DisplayState)`).
- `GammaHotkey/DisplayState.cs` y `DisplayStatusKind.cs`: estado por monitor (`DeviceName`, `Label`, `MonitorIds`, `BaselineRamp`, `LastAppliedRamp`, `AppliedProfile`, `AppliedAdjustment`, `Overridden`, `RestoreFailed`, `Hdr`) y texto formateado para UI y logs.
- `GammaHotkey/GammaController.cs`: núcleo de lógica y máquina de estados con delegados inyectables (`screenNames`, `read`, `write`, `label`, `isHdr`, `monitorIds`) para pruebas sin hardware; gestiona captura de baseline, aplicación y vista previa en vivo, detección de sobrescrituras (`CheckForOverrides`), omisión/restauración HDR (`SkipIfHdr`), restauración selectiva (`Restore`) y cambios de topología (`HandleDisplayChange`).
- `GammaHotkey/Hotkey.cs`: formato canónico `Ctrl+Alt+Shift+Key`, reglas de validación (F1–F12 solas o con modificadores; `A–Z` y `0–9` requieren `Ctrl` o `Alt`; sin numpad ni tecla Win) y traducción desde teclas WPF (`FromKeyPress`) a flags de `RegisterHotKey`.
- `GammaHotkey/AppSettings.cs`: persistencia atómica en `%LOCALAPPDATA%\GammaHotkey\settings.json` (temporal + `File.Replace` con `.bak`), esquema v2 con migración desde v1 (`MigrateV1`), copia de seguridad de archivos inválidos (`settings.invalid-<timestamp>.json`) y validación de unicidad de nombres y atajos (incluido `BaselineHotkey`).
- `GammaHotkey/NativeMethods.cs`: capa P/Invoke de GDI, DisplayConfig/CCD (nombres de monitor, `monitorDevicePath`, detección HDR con `AdvancedColorInfo2` y fallback pre-24H2), barra de título oscura DWM, hotkeys globales y detección de conflictos AltGr (`AltGrCharacter`).
- `GammaHotkey/Log.cs`: log diario sincronizado en `%LOCALAPPDATA%\GammaHotkey\logs\gamma-hotkey-YYYYMMDD.log`; conserva los 5 archivos más recientes y nunca lanza excepciones.
- `GammaHotkey/MainWindow.xaml` y `MainWindow.xaml.cs`: ventana única WPF (`MAIN` y `SETTINGS`), temas `Light`/`Dark`/`System`, sliders con vista previa en vivo (`previewTimer` 100 ms), captura de atajos, `WndProc` (`WM_HOTKEY`, `WM_DISPLAYCHANGE`, `WM_INPUTLANGCHANGE`, `WM_SETTINGCHANGE`), polling de sobrescrituras (`monitorTimer` 5 s), debounce de cambios de pantalla/suspensión (`displayTimer` 600 ms), menú dinámico de bandeja (`NotifyIcon`), registro de inicio en `HKCU\...\Run` y `EmergencyRestore`/`PanicRestore`.
- `GammaHotkey/app.manifest` y `GammaHotkey/Fonts/`: manifiesto `asInvoker` con DPI `PerMonitorV2` y recurso `Silkscreen-Bold.ttf` (`OFL.txt`).
- `GammaHotkey.Tests/GammaHotkeyTests.cs`: suite unitaria xUnit v3 que prueba `GammaRamp`, `GammaController`, `AppSettings`, `Hotkey`, `Log` y helpers de `NativeMethods` mediante `InternalsVisibleTo` y dobles en memoria.

## Convenciones y restricciones
- **Idioma, estilo y flujo Git:**
  - Todo el código, identificadores, comentarios, textos de UI, mensajes de estado/error, logs y documentación deben escribirse en **inglés**.
  - Commits en inglés con [Conventional Commits](https://www.conventionalcommits.org/) y ámbito claro (`fix(ui): ...`, `feat(profile): ...`, `fix(controller): ...`, `docs: ...`, `test: ...`, `chore(release): ...`). Mantener un cambio lógico por PR y añadir tests para toda nueva lógica.
  - Cumplir `.editorconfig` (namespaces *file-scoped*, llaves en nueva línea, `System.*` primero, `var` preferido, 4 espacios en `.cs`, 2 espacios en `.xaml`/`.csproj`/`.props`/`.json`/`.yml`). En `Release`, cualquier warning rompe la compilación (`TreatWarningsAsErrors = true`).
- **Seguridad de gamma (invariantes obligatorios):**
  - Nunca reportar una pantalla como `Confirmed` sin releer la rampa (`GetDeviceGammaRamp`) y verificar `observed.Matches(target)` dentro de `ReadbackTolerance` (1024).
  - Nunca sobrescribir ni restaurar una rampa alterada por otro software: comprobar propiedad (`current.Matches(LastAppliedRamp)`) antes de restaurar; si cambió externamente, liberar propiedad (`LastAppliedRamp = null`, `AppliedProfile = null`, `AppliedAdjustment = default`) y marcar `RestoreSkipped` u `Overridden`.
  - Prohibido modificar la clave de registro `GdiICMGammaRange` (`HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ICM`) o elevar privilegios (`asInvoker`).
  - Nunca capturar ni aplicar perfiles en pantallas con HDR activo (`IsHdr`): si HDR se activa sobre una rampa controlada por la app, restaurarla primero antes de marcar `Skipped: HDR active`.
  - Toda ruta de salida, cierre de sesión, fallo no controlado o pánico (`Ctrl+Alt+Shift+Backspace`) debe intentar restaurar sin lanzar excepciones (`EmergencyRestore` serializado con `restoreGate`).
- **Aislamiento y cero dependencias externas:**
  - No añadir paquetes NuGet al proyecto principal `GammaHotkey.csproj` salvo necesidad justificada; mantener el ejecutable portable compacto.
  - Mantener la lógica de negocio y control de rampas en `GammaRamp`, `GammaProfile`, `GammaController`, `AppSettings` y `Hotkey` desacoplada de WPF y Win32 reales mediante los delegados de `GammaController`.
- **UI WPF, tokens de tema y sobriedad visual:**
  - Usar exclusivamente los `DynamicResource` de paleta definidos en `MainWindow.xaml` y actualizados en `ApplyTheme()` (`Background`, `Surface`, `Field`, `Text`, `Muted`, `Accent`, `Outline`, `Warning`, `Hover`, `AccentHover`). Prohibido hardcodear colores hexadecimales fuera de esos dos puntos; mantener ambos sincronizados.
  - Mantener la UI minimalista y sin relleno: no añadir textos explicativos redundantes, avisos decorativos en el pie de página ni controles duplicados; consolidar validaciones y advertencias en el `TextBlock` `Note` del pie.
  - Conservar `AutomationProperties.Name` en controles interactivos y el ajuste automático a `SystemParameters.WorkArea` para pantallas pequeñas.
- **Persistencia segura:**
  - Guardar `settings.json` de forma atómica (temporal + `File.Replace` conservando `.bak`) y solo si `IsValid()` es verdadero. Ante JSON corrupto o esquema no soportado, copiar el archivo original a `settings.invalid-<timestamp>.json` y arrancar con valores por defecto seguros.
  - Conservar `JavaScriptEncoder.UnsafeRelaxedJsonEscaping` para que los atajos se guarden legibles (`Ctrl+Alt+G`).

## Trampas conocidas (Gotchas)
- **`GammaProfile.Displays` (`null` vs `[]` vs sin ID):** `null` aplica a todas las pantallas y `[]` a ninguna, pero una pantalla sin `MonitorIds` (`MonitorIds.Count == 0`) no tiene interruptor en UI y `Targets(display)` siempre devuelve `true` para no excluirla silenciosamente. El primer cambio de interruptor materializa la lista de monitores conectados.
- **`default(Adjustment)` no es neutro:** `Adjustment(Gamma, Brightness, Contrast)` por defecto es `(0, 0, 0)`, que está fuera de rango; el estado neutro es `(1.0, 0.0, 1.0)`. Construir siempre desde un `GammaProfile`.
- **Colisiones de nombres WPF vs WinForms:** al activar `UseWPF` y `UseWindowsForms`, tipos como `Application`, `MessageBox`, `Brush`, `Button`, `CheckBox`, `Color`, `TextBox` y `Orientation` colisionan. Usar los alias explícitos de `MainWindow.xaml.cs`/`Program.cs` (`WF = System.Windows.Forms`, etc.) y conservar `<NoWarn>$(NoWarn);WFO0003</NoWarn>` porque el DPI lo declara `app.manifest`.
- **Peculiaridades de controles WPF en `MainWindow`:**
  - `AdjustmentSlider_ValueChanged` se dispara durante `InitializeComponent()` antes de crear `fields` (requiere `if (loading || fields is null) return;`).
  - Al renombrar un perfil en `RefreshProfileList()`, limpiar `ProfileSelect.SelectedIndex = -1` antes de reasignar `ItemsSource` para forzar que el `ComboBox` cerrado muestre el nuevo nombre.
  - Re-seleccionar el perfil activo no dispara `SelectionChanged`; `ProfileSelect_PreviewMouseLeftButtonUp` gestiona la reaplicación manual (útil tras un override externo).
- **Menú de bandeja WinForms:** el carácter `&` en nombres de perfil se interpreta como mnemónico en `ToolStripMenuItem` y debe escaparse (`Replace("&", "&&")`). Todo callback de `NotifyIcon` debe despacharse vía `Dispatcher.Invoke`.
- **Afinidad de hilo en `EmergencyRestore`:** puede ejecutarse fuera del hilo UI (p. ej. desde `AppDomain.UnhandledException`); el suscriptor de `controller.Changed` debe comprobar `Dispatcher.CheckAccess()` antes de llamar a `UpdateView()` para que el logging siga funcionando sin excepción.
- **Límite de rampa de Windows y detección HDR:** Windows rechaza rampas con desviación > 32768 respecto a la identidad (`IsSafe()`). Para HDR, `NativeMethods.IsHdr` consulta `AdvancedColorInfo2` (Windows 11 24H2+) y hace fallback a `AdvancedColorInfo` (`(info.Value & 0b110) == 0b010`) en versiones anteriores.
- **Marshaling UTF-16 en `ToUnicodeEx`:** `NativeMethods.AltGrCharacter` usa `CharSet.Unicode`, buffer `char[]` y flag `0x4` (preserva *dead keys*); un marshaling incorrecto provoca fallos de memoria (cubierto por test de regresión).
- **Versionado en releases:** `.github/workflows/release.yml` exige que el tag `vX.Y.Z` coincida exactamente con `<Version>` en `GammaHotkey/GammaHotkey.csproj` y extrae las notas de la sección `[X.Y.Z]` de `CHANGELOG.md`.
- **Estado estático en tests de `Log`:** `Log.Folder` es estático y mutable; `LogKeepsOnlyTheNewestFiveFiles` lo redirige a un directorio temporal, lo que debe tenerse en cuenta si se añaden tests concurrentes que escriban logs.

## Divulgación progresiva
- `README.md`: visión general, uso, modelo de seguridad/recuperación y solución de problemas.
- `.github/CONTRIBUTING.md`: reglas de contribución, Conventional Commits e invariantes de seguridad de gamma.
- `.github/workflows/ci.yml` y `.github/workflows/release.yml`: flujo exacto de CI, verificación de formato, empaquetado portable `win-x64`, `SHA256SUMS.txt` y *build provenance*.
- `CHANGELOG.md`: historial de decisiones de UX, migraciones (`schemaVersion` 1 → 2) y regresiones corregidas.
- `.editorconfig` y `Directory.Build.props`: reglas de estilo, analizadores y políticas de compilación en `Release`.
