# FirmarPDF

**Español** | [English](#firmarpdf-in-english)

<p align="center">
  <img src="design/icon.svg" alt="Icono de FirmarPDF: una pluma que traza una firma" width="140">
</p>

Aplicación de escritorio para firmar documentos PDF. Todo se hace en tu ordenador: ningún archivo se sube a Internet.

<p align="center">
  <a href="https://apps.microsoft.com/detail/9nlbk9x5bkxt?mode=direct"><img src="https://get.microsoft.com/images/es%20dark.svg" alt="Descargar de Microsoft Store" width="200"></a>
</p>

<p align="center">
  <img src="store/capturas/es/1-documento.png" alt="FirmarPDF con un documento relleno y firmado" width="100%">
</p>

| Dibuja tu firma | Usa una foto | Escribe tu nombre |
|:---:|:---:|:---:|
| <img src="store/capturas/es/2-dibujar.png" alt="Ventana para dibujar la firma y mejorar el trazo"> | <img src="store/capturas/es/3-foto.png" alt="Ventana para recortar la foto de la firma"> | <img src="store/capturas/es/4-escribir.png" alt="Ventana para escribir el nombre y elegir un estilo"> |

## Descargar

Instálala desde Microsoft Store: así se actualiza sola y Windows no muestra avisos al abrirla.

<a href="https://apps.microsoft.com/detail/9nlbk9x5bkxt?mode=direct"><img src="https://get.microsoft.com/images/es%20dark.svg" alt="Descargar de Microsoft Store" width="200"></a>

También puedes descargar `FirmarPDF.exe` desde [Releases](https://github.com/diegoorta4/FirmarPDF/releases), sin instalar nada. Necesita Windows 10 u 11 de 64 bits.

## Qué hace

- Abre un PDF desde el botón o arrastrándolo a la ventana.
- Crea tu firma y tus iniciales de tres formas: dibujándolas con ratón o lápiz (con presión), a partir de una foto o escribiendo tu nombre.
- Recorta la foto de la firma para usar solo la parte que elijas.
- Mejora la firma dibujada: el botón «Mejorar trazo» suaviza el temblor del ratón, con intensidad ajustable y sin perder el dibujo original.
- Coloca la firma, textos y marcas (cruz, verificación, punto, recuadro y línea). Se pueden mover por todo el documento y cambiar de tamaño.
- Selecciona con la flecha cualquier cosa añadida para moverla, copiarla, cortarla, pegarla, cambiar su tamaño o eliminarla, con botones, con el teclado o con el botón derecho.
- Deshace y rehace cualquier cambio con los botones de arriba o con Ctrl + Z y Ctrl + Y.
- Escribe textos con la letra y el tamaño del documento, en negro. Se puede cambiar el tipo de letra, el tamaño, la negrita, la cursiva y el color, también después de colocarlos.
- Usa la misma paleta de colores, parecida a la de Word, para textos, marcas, firma e iniciales.
- Guarda una copia firmada sin tocar el original.
- Firma con certificado digital: uno instalado en Windows, el del DNI electrónico o un archivo `.p12` o `.pfx`.
- Está en español, inglés, catalán, francés, alemán, italiano y portugués. El idioma se cambia con el botón que hay junto a «Abrir PDF».

## Firma visual y firma con certificado

- **Visual:** es un dibujo sobre la página. No demuestra quién ha firmado.
- **Con certificado:** identifica al titular del certificado y delata cualquier cambio posterior en el documento. Usa el formato europeo PAdES (nivel básico, sin sello de tiempo). No se dibuja en la página: se ve en el panel de firmas del lector de PDF.

Para usar el DNI electrónico hace falta un lector, y que Windows reconozca la tarjeta. El PIN lo pide Windows: FirmarPDF no lo ve. Tampoco guarda el certificado ni la contraseña del archivo.

Un PDF que ya tiene una firma con certificado no se puede firmar otra vez con FirmarPDF, porque la firma anterior dejaría de ser válida.

## Dónde se guarda tu firma

En `%LOCALAPPDATA%\FirmarPDF\signatures.dat`, cifrada por Windows para tu usuario. Otro usuario, u otro ordenador, no puede abrir una copia de ese archivo. No protege frente a alguien que use tu ordenador con tu sesión abierta, ni frente a un virus.

Si cambias de ordenador o reinstalas Windows, tendrás que crear la firma de nuevo.

## Desarrollo

Necesita el SDK de .NET 10.

```powershell
dotnet run --project src/FirmaPdf.Desktop
dotnet test tests/FirmaPdf.Tests
dotnet publish src/FirmaPdf.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

La versión para Android está en desarrollo. Necesita además el SDK de Android, el JDK 21 y `dotnet workload install android`:

```powershell
dotnet publish src/FirmaPdf.Android -c Release -o publish/android
```

| Carpeta | Contenido |
|---|---|
| `src/FirmaPdf.Core` | Trazos, fotos, texto, colocación y escritura del PDF. Sin interfaz. |
| `src/FirmaPdf.App` | Interfaz con Avalonia, la misma para todos los sistemas. |
| `src/FirmaPdf.Desktop` | Programa para Windows. |
| `src/FirmaPdf.Android` | Aplicación para Android. |
| `tests/FirmaPdf.Tests` | Tests del núcleo y de la interfaz. |
| `design` | Icono de la aplicación. |

## Añadir un idioma

1. Copia `src/FirmaPdf.App/Assets/Languages/es.json` con el código del idioma, por ejemplo `gl.json`, y traduce los textos. Deja igual lo que va entre llaves, como `{0}`.
2. Añade el código a la lista `Codes` de `src/FirmaPdf.App/Localizer.cs`.
3. Ejecuta `dotnet test tests/FirmaPdf.Tests`: avisa si falta algún texto.

## Próxima fase

Terminar la versión para Android: firma con certificado y con DNI electrónico.

## Licencia

MIT. Consulta [LICENSE](LICENSE).

## Componentes de terceros

Avalonia, PDFsharp 6.2 y PDFtoImage (MIT), PdfPig (Apache 2.0), PDFium y SkiaSharp (con sus propias licencias). Las fuentes Great Vibes, Sacramento, Allura y Mr Dafoe usan la SIL Open Font License, incluida junto a cada una. Los textos completos están en [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

---

# FirmarPDF in English

[Español](#firmarpdf) | **English**

<p align="center">
  <img src="design/icon.svg" alt="FirmarPDF icon: a pen nib drawing a signature" width="140">
</p>

Desktop app for signing PDF documents. Everything happens on your computer: no file is uploaded to the Internet.

<p align="center">
  <a href="https://apps.microsoft.com/detail/9nlbk9x5bkxt?mode=direct"><img src="https://get.microsoft.com/images/en-us%20dark.svg" alt="Download from the Microsoft Store" width="200"></a>
</p>

<p align="center">
  <img src="store/capturas/en/1-documento.png" alt="FirmarPDF with a filled-in and signed document" width="100%">
</p>

| Draw your signature | Use a photo | Type your name |
|:---:|:---:|:---:|
| <img src="store/capturas/en/2-dibujar.png" alt="Window for drawing the signature and improving the strokes"> | <img src="store/capturas/en/3-foto.png" alt="Window for cropping the photo of the signature"> | <img src="store/capturas/en/4-escribir.png" alt="Window for typing the name and choosing a style"> |

## Download

Install it from the Microsoft Store: that way it updates itself and Windows shows no warnings when you open it.

<a href="https://apps.microsoft.com/detail/9nlbk9x5bkxt?mode=direct"><img src="https://get.microsoft.com/images/en-us%20dark.svg" alt="Download from the Microsoft Store" width="200"></a>

You can also download `FirmarPDF.exe` from [Releases](https://github.com/diegoorta4/FirmarPDF/releases), with nothing to install. It needs 64-bit Windows 10 or 11.

## What it does

- Opens a PDF with the button or by dragging it onto the window.
- Creates your signature and initials in three ways: drawing them with a mouse or pen (with pressure), from a photo, or by typing your name.
- Crops the photo of your signature, so only the part you choose is used.
- Improves a drawn signature: the "Improve strokes" button smooths out mouse shake, with adjustable intensity and without losing the original drawing.
- Places your signature, text and marks (cross, check mark, dot, box and line). You can move them anywhere in the document and resize them.
- Lets you select anything you added with the arrow, then move, copy, cut, paste, resize or delete it with the buttons, the keyboard or the right mouse button.
- Undoes and redoes any change with the buttons at the top or with Ctrl + Z and Ctrl + Y.
- Writes text in the document's own font and size, in black. You can change the font, size, bold, italic and colour, even after placing it.
- Uses the same colour palette, similar to Word's, for text, marks, signature and initials.
- Saves a signed copy without touching the original.
- Signs with a digital certificate: one installed in Windows, the one on an electronic ID card, or a `.p12` or `.pfx` file.
- Is available in Spanish, English, Catalan, French, German, Italian and Portuguese. Change the language with the button next to "Open PDF".

## Visual and certificate signatures

- **Visual:** a drawing on the page. It does not prove who signed.
- **With a certificate:** it identifies the holder of the certificate and reveals any later change to the document. It uses the European PAdES format (basic level, without a timestamp). It is not drawn on the page: it appears in the signature panel of the PDF reader.

An electronic ID card needs a reader, and Windows has to recognise the card. Windows asks for the PIN: FirmarPDF never sees it. It does not store the certificate or the password of the file either.

A PDF that already has a certificate signature cannot be signed again with FirmarPDF, because the earlier signature would stop being valid.

## Where your signature is stored

In `%LOCALAPPDATA%\FirmarPDF\signatures.dat`, encrypted by Windows for your user account. Another user, or another computer, cannot open a copy of that file. It does not protect you from someone using your computer while you are signed in, or from malware.

If you change computers or reinstall Windows, you will have to create your signature again.

## Development

You need the .NET 10 SDK.

```powershell
dotnet run --project src/FirmaPdf.Desktop
dotnet test tests/FirmaPdf.Tests
dotnet publish src/FirmaPdf.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

The Android version is under development. It also needs the Android SDK, JDK 21 and `dotnet workload install android`:

```powershell
dotnet publish src/FirmaPdf.Android -c Release -o publish/android
```

| Folder | Contents |
|---|---|
| `src/FirmaPdf.Core` | Strokes, photos, text, placement and PDF writing. No interface. |
| `src/FirmaPdf.App` | Interface, built with Avalonia and shared by every system. |
| `src/FirmaPdf.Desktop` | Windows program. |
| `src/FirmaPdf.Android` | Android app. |
| `tests/FirmaPdf.Tests` | Tests for the core and the interface. |
| `design` | The app icon. |

## Adding a language

1. Copy `src/FirmaPdf.App/Assets/Languages/es.json`, name it with the language code, for example `gl.json`, and translate the texts. Leave anything in braces, such as `{0}`, unchanged.
2. Add the code to the `Codes` list in `src/FirmaPdf.App/Localizer.cs`.
3. Run `dotnet test tests/FirmaPdf.Tests`: it tells you if any text is missing.

## Next phase

Finishing the Android version: signing with a certificate and with the Spanish electronic ID card.

## License

MIT. See [LICENSE](LICENSE).

## Third-party components

Avalonia, PDFsharp 6.2 and PDFtoImage (MIT), PdfPig (Apache 2.0), PDFium and SkiaSharp (under their own licenses). The Great Vibes, Sacramento, Allura and Mr Dafoe fonts use the SIL Open Font License, included next to each one. The full texts are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
