<div align="center">
  <img src="Assets/icon-source.png" alt="Dynamic Island para Windows 11" width="128" />
  <h1>Dynamic Island para Windows 11</h1>
  <p>
    Una <strong>Dynamic Island</strong> ligera, fluida y nativa para el escritorio de Windows 11.<br/>
    Muestra la hora, controla tu música con Spotify (vía GSMTC) y monitorea tu consumo de tokens de IA.
  </p>

  <p>
    <img src="https://img.shields.io/badge/Windows-11%20%2F%2010-0078D6?style=for-the-badge&logo=windows11&logoColor=white" alt="Windows 11" />
    <img src="https://img.shields.io/badge/.NET%208-WPF-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 8 WPF" />
    <img src="https://img.shields.io/badge/C%23-Win32%20%2B%20WinRT-239120?style=for-the-badge&logo=csharp&logoColor=white" alt="C#" />
    <a href="LICENSE"><img src="https://img.shields.io/badge/Licencia-MIT-FBBF24?style=for-the-badge" alt="Licencia MIT" /></a>
  </p>
</div>

---

## Características principales

- **Tres modos visuales con animación de resorte (`SpringAnimator`):**
  - **Clásico:** píldora compacta con la hora, indicador de reproducción y porcentaje de cuota IA opcional.
  - **Barra delgada:** línea discreta en el borde superior (110 × 5 px) pensada para no estorbar pestañas ni barras de título; se expande al pasar el cursor exactamente sobre ella.
  - **Barra ancha:** muestra carátula, título, artista, cuota de IA y hora en todo momento.
- **Vista expandida al pasar el cursor:**
  - Carátula del álbum, título, artista, barra de progreso en tiempo real y controles multimedia (**Anterior**, **Play/Pausa**, **Siguiente**).
  - Acceso directo a **Configuración** (botón de engranaje) y la hora en la cabecera.
  - Sin OAuth ni Web API de Spotify: lee y controla el audio mediante la API nativa de Windows **GSMTC** (`Windows.Media.Control`).
- **Modo automático inteligente:** cambia de forma fluida según tu actividad en el monitor principal (con prioridad en este orden):
  1. **App maximizada, pantalla completa o acoplada (Snap / pantalla dividida):** se reduce a **Barra delgada** para dejar libres las pestañas del navegador o ventanas lado a lado.
  2. **Música en reproducción:** pasa al modo elegido para música (por defecto **Barra ancha**).
  3. **Escritorio en reposo:** vuelve al modo de escritorio (por defecto **Clásico**).
- **Monitor de cuota y tokens de IA:** seguimiento integrado en la píldora colapsada y vista expandida (más detalle abajo).
- **15 temas de color** con transiciones suaves (`Medianoche`, `Spotify`, `Océano`, `Atardecer`, `Violeta`, `Ámbar`, `Menta`, `Rosa`, `Rojo`, `Cian`, `Lima`, `Naranja`, `Carbón` y `Nieve`).
- **Comportamiento nativo en Windows 11:**
  - Ventana transparente sin bordes, siempre visible (`Always on Top`) y oculta de `Alt + Tab` y de la barra de tareas (`WS_EX_TOOLWINDOW`).
  - No roba el foco al pasar el mouse o pulsar botones (`WS_EX_NOACTIVATE` + `MA_NOACTIVATE`).
  - **Click-through estricto:** `WM_NCHITTEST` devuelve `HTTRANSPARENT` fuera de la geometría exacta de la píldora para que todos los clics lleguen a tus apps de fondo.

---

## Monitor de cuota de IA (Tokens)

Actívalo desde **Configuración → CUOTA DE IA (TOKENS)** para ver tus tokens restantes sin salir de lo que estás haciendo:

| Servicio | Qué lee y cómo funciona |
|---|---|
| **Antigravity** | Detecta automáticamente el modelo activo (`settings.json`) y suma el consumo real (`input_tokens + output_tokens`) desde las sesiones locales (`transcript.jsonl`) en ventana de **5 horas** y **semanal (7 días)**, desglosado por familia (**Gemini**, **Claude** y **GPT**), con límites calibrables en Ajustes. |
| **Claude** | Lee automáticamente la sesión local de Claude Code (`~/.claude/.credentials.json`) para mostrar la cuota de 5 h y su reinicio, o usa tu `ANTHROPIC_API_KEY` / límite manual. |
| **Codex** | Lee automáticamente `~/.codex/auth.json` o las sesiones locales en `~/.codex/sessions/*.jsonl`, o bien `OPENAI_API_KEY` / límite manual. |
| **Personalizado** | Consulta un endpoint JSON propio (`remaining_tokens`, `limit_tokens`, `remaining_percent`) o lleva el control con límite manual. |

> **Privacidad:** Todas tus preferencias y cualquier API Key que decidas guardar se almacenan **fuera del repositorio** en `%APPDATA%\DynamicIsland\settings.json`. Las claves se cifran localmente mediante Windows DPAPI (`crypt32.dll`) ligado a tu usuario.

---

## Requisitos

- Windows 10 (1903+) o Windows 11.
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) para compilar (o .NET 8 Desktop Runtime para ejecutar el binario compilado).
- Spotify u otro reproductor compatible con los controles multimedia de Windows (opcional).

---

## Instalación y compilación

```powershell
git clone https://github.com/JaimeVGA/Dynamic_Island_Windows.git
cd Dynamic_Island_Windows
dotnet build -c Release
```

El ejecutable compilado queda en:

```text
bin\Release\net8.0-windows10.0.19041.0\DynamicIsland.exe
```

También puedes iniciar la aplicación directamente con:

```powershell
dotnet run -c Release
```

### Crear acceso directo rápido

Genera un acceso directo en el **Escritorio** (y opcionalmente en el **Menú Inicio** con `-StartMenu`):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\Crear-AccesoDirecto.ps1 -StartMenu
```

### Publicar versión portátil (self-contained)

Para generar un paquete ejecutable independiente sin requerir .NET instalado en el equipo destino:

```powershell
dotnet publish -c Release -r win-x64 --self-contained -o publish
```

---

## Uso y configuración

- **Expandir / contracción:** pasa el mouse exactamente sobre la píldora para abrirla; al salir, se contrae con animación de resorte.
- **Abrir ajustes:** pulsa el icono de engranaje en la isla expandida, haz doble clic en el icono de la bandeja del sistema o clic derecho → *Configuración…*.
- **Cerrar:** clic derecho en el icono de la bandeja → *Salir*.

| Sección | Opciones disponibles |
|---|---|
| **Modo automático** | Activa el cambio inteligente y elige qué modo usar con apps maximizadas/acopladas, con música o en el escritorio. |
| **Modo** | Selección manual fija (`Clásico`, `Barra delgada` o `Barra ancha`) cuando el automático está apagado. |
| **Tema** | 15 paletas de color predefinidas con transición animada. |
| **Cuota de IA (Tokens)** | Activa el indicador de IA, elige proveedor, límites de 5 h / 7 d o API Key cifrada, y prueba la lectura en vivo. |
| **Reloj** | Formato de 12 h o 24 h sincronizado al cambio de minuto. |
| **Sistema** | Iniciar automáticamente con Windows (`HKCU\...\Run`). |

---

## Estructura del proyecto

```text
├── Animation/
│   └── SpringAnimator.cs   # Integrador masa-resorte-amortiguador (Euler semi-implícito)
├── Assets/
│   ├── app.ico             # Icono multi-resolución (16px a 256px)
│   └── icon-source.png     # Imagen base del icono
├── Interop/
│   └── Win32.cs            # P/Invoke: estilos de ventana, Snap/maximizado y DPAPI
├── Services/
│   ├── AiUsageService.cs   # Lector de cuota y consumo de tokens (Antigravity, Claude, Codex, Custom)
│   ├── MediaService.cs     # Integración con Windows GSMTC (Spotify y medios)
│   ├── Settings.cs         # Persistencia JSON en %APPDATA% y registro de inicio
│   ├── Themes.cs           # 15 temas dinámicos con animación de color
│   └── TrayService.cs      # Icono y menú en la bandeja del sistema
├── scripts/
│   └── Crear-AccesoDirecto.ps1
├── MainWindow.xaml(.cs)    # Ventana transparente fija, hover, hit-test y vistas de la isla
└── SettingsWindow.xaml(.cs)# Ventana de configuración
```

---

## Detalles técnicos y limitaciones

- **Cero dependencias externas NuGet:** compilado sobre `net8.0-windows10.0.19041.0` usando WinRT nativo para GSMTC, `HttpClient` y P/Invoke directo.
- **Sin parpadeo al animar:** la ventana mantiene un tamaño fijo transparente; solo se animan las dimensiones y radios del borde interno (`Pill`).
- **Limitaciones conocidas:**
  - No se superpone sobre juegos en modo pantalla completa exclusiva.
  - Se posiciona únicamente en el monitor principal.
  - La detección de ventanas maximizadas o en pantalla dividida evalúa la ventana en primer plano.

---

## Licencia

Distribuido bajo la licencia [MIT](LICENSE).
