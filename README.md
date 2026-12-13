# FirmaPDF

Aplicación de escritorio para firmar documentos PDF. Todo se hace en tu ordenador: ningún archivo se sube a Internet.

## Qué hace

- Abre un PDF desde el botón o arrastrándolo a la ventana.
- Crea tu firma y tus iniciales de tres formas: dibujándolas con ratón o lápiz (con presión), a partir de una foto o escribiendo tu nombre.
- Coloca la firma, textos y marcas (cruz, verificación, punto, recuadro y línea). Se pueden mover por todo el documento y cambiar de tamaño.
- Selecciona con la flecha cualquier cosa añadida para moverla, copiarla, cortarla, pegarla, cambiar su tamaño o eliminarla, con botones, con el teclado o con el botón derecho.
- Deshace y rehace cualquier cambio con los botones de arriba o con Ctrl + Z y Ctrl + Y.
- Escribe textos con la letra y el tamaño del documento, en negro. Se puede cambiar el tipo de letra, el tamaño, la negrita, la cursiva y el color, también después de colocarlos.
- Usa la misma paleta de colores, parecida a la de Word, para textos, marcas, firma e iniciales.
- Guarda una copia firmada sin tocar el original.
- Está en español, inglés, catalán, francés, alemán, italiano y portugués. El idioma se cambia con el botón que hay junto a «Abrir PDF».

La firma es **visual**: es un dibujo sobre la página, no una firma con certificado digital.

## Dónde se guarda tu firma

En `%LOCALAPPDATA%\FirmaPDF\signatures.json`, sin cifrar. Quien tenga acceso a tu usuario de Windows puede leerla.

## Desarrollo

Necesita el SDK de .NET 10.

```powershell
dotnet run --project src/FirmaPdf.App
dotnet test
dotnet publish src/FirmaPdf.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

| Carpeta | Contenido |
|---|---|
| `src/FirmaPdf.Core` | Trazos, fotos, texto, colocación y escritura del PDF. Sin interfaz. |
| `src/FirmaPdf.App` | Interfaz con Avalonia. |
| `tests/FirmaPdf.Tests` | Tests del núcleo. |

## Añadir un idioma

1. Copia `src/FirmaPdf.App/Assets/Languages/es.json` con el código del idioma, por ejemplo `gl.json`, y traduce los textos. Deja igual lo que va entre llaves, como `{0}`.
2. Añade el código a la lista `Codes` de `src/FirmaPdf.App/Localizer.cs`.
3. Ejecuta `dotnet test`: avisa si falta algún texto.

## Próxima fase

Versión para Android.

## Licencia

MIT. Consulta [LICENSE](LICENSE).

## Componentes de terceros

Avalonia, PDFsharp 6.2 y PDFtoImage (MIT), PdfPig (Apache 2.0), PDFium y SkiaSharp (con sus propias licencias). Las fuentes Great Vibes, Sacramento, Allura y Mr Dafoe usan la SIL Open Font License, incluida junto a cada una.
