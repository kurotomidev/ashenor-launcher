# Ashenor Launcher

Launcher autónomo para Windows de los jugadores del servidor Cobblemon de Ashenor. El jugador abre
**`Ashenor Launcher.exe`** y pulsa **Jugar**: el launcher descarga Minecraft Java 1.21.1, Fabric, Java 21 y el
pack del servidor, inicia sesión con Microsoft y entra directamente en Ashenor.
No usa Modrinth App, CurseForge, Prism ni el launcher oficial, ni sus perfiles o sesiones.

## Para el jugador

Requisitos: Windows 10/11 de 64 bits (ya incluye .NET Framework 4.8), una cuenta de Microsoft con
Minecraft: Java Edition y ~2 GB libres.

1. Copia en una carpeta `Ashenor Launcher.exe` y `Ashenor Launcher.exe.config` (los dos juntos).
2. Abre **`Ashenor Launcher.exe`** y pulsa **Jugar**.
   - La primera vez descarga alrededor de 1 GB y abre el navegador para iniciar sesión con Microsoft.
   - Las siguientes veces sólo consulta el manifiesto y descarga lo que haya cambiado.
3. Minecraft se abre con el paquete de recursos de Ashenor activo y entra en el servidor. En Multijugador
   queda además la entrada «Ashenor» con la misma dirección.

Otros botones: **Solo preparar** (descarga todo sin abrir el juego), **Cancelar**, **Abrir carpeta del juego** y
**Cambiar de cuenta / Cerrar sesión**.

En **Ajustes** se eligen antes de jugar la memoria, el tamaño de la interfaz, el idioma, pantalla completa o
ventana y la distancia de visión. Se escriben en `options.txt` una sola vez, al pulsar Jugar: lo que se cambie
después dentro de Minecraft se respeta. La dirección del servidor no se puede editar: la indica el pack.

Al abrirse, el launcher comprueba si hay una versión nueva de sí mismo, la instala y vuelve a abrirse.

### Dónde guarda cada cosa

```
%APPDATA%\AshenorLauncher\
  config.json        preferencias del jugador (memoria, entrada directa…) y última dirección del servidor
  sesion.dat         sesión de Microsoft/Minecraft cifrada con DPAPI (sólo este usuario de Windows)
  launcher.log       registro del launcher (sin tokens)
  minecraft\         versions, libraries, assets y runtime\java-runtime-delta (Java 21 de Mojang)
  instancia\         carpeta del juego de Ashenor
    mods\            gestionada por el launcher: sólo los mods del pack
    resourcepacks\   el paquete de Ashenor + los que añada el jugador
    options.txt, saves\, screenshots\, servers.dat ...   del jugador, se conservan
    .johto\          estado del pack, descargas en curso y mods ajenos retirados
```

## Para el administrador

### 1. Servicio del pack

El pack es el de **BetaMundos**. En el equipo anfitrión, abre `..\BetaMundos\SERVIR-PACK.cmd` (o
`..\BetaMundos\INICIAR.cmd`, que también lo sirve junto al servidor). Publica `distribucion\pack\manifest.json` y
`distribucion\pack\objects\` en `http://127.0.0.1:8089/manifest.json`. Déjalo abierto mientras se juega.

Para otros equipos, sirve el mismo contenido de `distribucion\pack\` por **HTTPS** (primero `objects/`, por último
`manifest.json`). El launcher sólo acepta HTTP en el propio equipo (127.0.0.1/localhost).

### 2. Configurar el launcher antes de repartirlo

Edita `Ashenor Launcher.exe.config`:

```xml
<add key="ManifestUrl" value="https://tu-dominio/manifest.json" />
<add key="ServerAddress" value="tu-dominio-o-ip:25565" />
<add key="MicrosoftClientId" value="00000000-0000-0000-0000-000000000000" />
```

`build.cmd` no sobrescribe un `.config` que ya tenga estos valores.

### 3. Identificador de aplicación de Microsoft (necesario para jugar en el servidor)

El inicio de sesión usa el ID de cliente público registrado para Ashenor. Sin él, el launcher prepara el pack y
Minecraft, y avisa: «Inicio de sesión bloqueado… MicrosoftClientId». Para obtenerlo:

1. Azure Portal → Microsoft Entra ID → Registros de aplicaciones → Nuevo registro.
   Cuentas: **solo cuentas personales de Microsoft**. Redireccionamiento: **Cliente público/nativo (móvil y
   escritorio)** con `http://localhost`. En Autenticación, **Permitir flujos de cliente público: Sí**.
2. Copia el **Id. de aplicación (cliente)** en `MicrosoftClientId`.
3. Pide a Mojang acceso a los servicios de Minecraft para ese ID: https://aka.ms/mce-reviewappid
   Hasta que lo aprueben, Microsoft y Xbox aceptan la cuenta pero Minecraft responde 403; el launcher lo indica
   como «Bloqueado en: Minecraft… Mojang aún no lo ha autorizado».

El servidor mantiene `online-mode=true`; el launcher no ofrece modo sin conexión.

## Compilar

Requisitos: .NET SDK 6 o posterior y el *targeting pack* de .NET Framework 4.8.

```
build.cmd
```

## Pruebas

```
tests\ejecutar-pruebas.cmd
```

- **Simuladas** (siempre): servidor HTTP de pruebas con cortes de conexión y archivos incorrectos, y servicios
  de Microsoft/Xbox/Minecraft simulados. Cubren manifiesto, instalación limpia, segunda apertura, actualización
  con retirada de mods, interrupción y reintento, `options.txt`, `servers.dat`, argumentos y cuenta.
- **Integración real** (si responde `http://127.0.0.1:8089`): pack real del servicio, Minecraft/Fabric/Java
  descargados de Mojang y Fabric, y arranque real del juego con una **sesión de prueba** y conexión directa.
  La conexión va al puerto 25599, donde un receptor simulado comprueba que el cliente se conecta y envía
  su nombre. Una conexión con cuenta real requiere el ID de aplicación aprobado.
- **Ventana del exe real** (`tests\prueba-interfaz.ps1`), manejada con mensajes Win32 y datos temporales.

## Estructura

```
src/JohtoLauncher/Core/   lógica sin interfaz
  PackManifest, PackSync         manifiesto y sincronización verificada de mods/recursos
  MinecraftInstaller, Downloader Minecraft, Fabric, assets y Java desde Mojang/Fabric
  MicrosoftAuth                  Microsoft (PKCE) → Xbox → XSTS → Minecraft; SessionStore (DPAPI)
  GameLauncher, Nbt              arranque, options.txt y servers.dat
  LauncherService                orquesta todo
src/JohtoLauncher/Ui/MainForm.cs  ventana
tests/                            pruebas
version-anterior-modrinth.zip     beta anterior basada en Modrinth App
```

## Publicar una versión nueva del launcher

1. Sube `<Version>` en `src/JohtoLauncher/JohtoLauncher.csproj` y ejecuta `build.cmd`.
2. En `..\BetaMundos`: `.\Publicar-Web.ps1 subir-launcher`. Sube el ejecutable firmado y después `launcher.json`,
   junto al manifiesto del pack. Cada launcher lo instala al abrirse.

La clave privada de firma está en `%APPDATA%\BetaMundosHosting\launcher-firma.xml` (cifrada para tu usuario de
Windows) y la pública en `src/JohtoLauncher/clave-publica.xml`. Si se pierde la privada, habrá que repartir a mano
un launcher con una clave nueva. El `.exe.config` del jugador no se actualiza.

## Cambiar la dirección del servidor

Cambia `servidorJuego` en `..\BetaMundos\pack.json` y publica el pack (`Publicar-Pack.ps1` y
`Publicar-Web.ps1 subir`). Los launchers la toman del manifiesto al abrirse; no hace falta un launcher nuevo.
