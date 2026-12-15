# Floaty

Floaty ist ein kompakter Windows-Bild- und PDF-Viewer auf Basis von WPF und .NET 10. Das Fenster ist verschiebbar, skalierbar und standardmäßig immer im Vordergrund. Dateien werden in Tabs verwaltet.

## Funktionen

- JPG/JPEG, PNG, BMP, GIF, TIFF, WebP und PDF
- Fenster über freie Bereiche der Kopfzeile oder optionale Move-Griffe unten links und rechts verschieben
- Schwebende Bild- und PDF-Leisten mit Fit/Zoom sowie Kamera-Schaltfläche für Bereichsaufnahmen; über die Kopfzeile ein- und ausblendbar
- Bild-Fit setzt Zoom und Schwenkung zurück; Strg+Mausrad zoomt bis zur Originalauflösung (bei kleinen Bildern bis 2× Fit), Shift+Mausrad scrollt horizontal und Ziehen verschiebt das Bild
- Auf Touchscreens lassen sich Bilder und PDFs mit einem Finger verschieben und nach dem Loslassen ausrollen, mit zwei Fingern diagonal scrollen und per Pinch-Geste zoomen; die Kopfzeile kann per Touch zum Verschieben des Fensters genutzt werden
- Auf PDFs markiert und kopiert Gedrückthalten mit anschließendem Ziehen Text; tiefer platzierte Auswahlgriffe ändern die Markierung, ein Tippen außerhalb der Griffe hebt sie auf. Die Kopieren-Schaltfläche kopiert nur ausgewählten Text. Schnelles PDF-Zoomen wird gebündelt, damit Render-Animationen nicht gegeneinander springen
- Die Bereichsaufnahme lässt sich per Maus oder Finger aufziehen; der nicht ausgewählte Canvas-Bereich wird abgedunkelt
- PDFium-Rendering mit Seitennavigation, Zoom, Textauswahl und Kopieren; sichtbare Seiten skalieren sofort auf die neue Zoomstufe, während die höhere Renderauflösung nachgeladen wird. `Shift`+Mausrad verschiebt die Seite horizontal bis zu ihren Rändern.
- Die vertikale PDF-Scrollbar bleibt fest rechts sichtbar; der Canvas endet links davon und PDF-Fit berücksichtigt diese nutzbare Breite. Horizontales Panning bleibt mit Shift+Mausrad ohne horizontale Leiste möglich.
- Einzeilige Werkzeugleiste mit platzsparenden Tabs; bei wenig Platz zeigen Tabs nur den Dateityp
- Beim Schließen eines Tabs wird zum zuletzt aktiven Tab gewechselt
- Wenn die Tabs nicht mehr passen, lassen sie sich über ein Symbol-Dropdown auswählen
- Schwebende PDF-Leiste für Seitenwechsel, Zoom, Fit und Kopieren; kontrastreiche dunkle Menüs
- Statussymbol für „Immer im Vordergrund“ mit Punkt über/unter dem Querstrich
- Einstellbarer, touchfreundlicher Resize-Rand mit 2-DIP-Umrandung sowie optionale Move-Griffe unten links und rechts
- Mindestfenstergröße von 350 × 150 DIP
- Umschaltbarer Dunkel-/Hellmodus; Menü-Popups übernehmen das gewählte Farbschema
- Hochauflösende PDF-Ausschnitte und Kopie des sichtbaren Viewer-Inhalts
- Datei-Dialog, Datei-/Ordner-Drop, Kommandozeilenargumente und Tab-Kontextmenü
- Single-Instance-Betrieb über Named Pipes
- Persistente Fenstergröße, Position, Always-on-top-Einstellung, optional letzte Dateien und letzte PDF-Seite je Datei
- Inno-Setup-Skript mit Explorer-„Öffnen mit“-Registrierung und Uninstall-Aufräumung

## Architektur

- WPF-Views in `Views/`, zustandsorientierte ViewModels in `ViewModels/`
- Datei-, Bild-, Clipboard-, Einstellungen- und IPC-Logik in `Services/`
- `PdfiumViewer.Net.WPF` liefert PDFium-Rendering und native PDF-Textauswahl; PDF-Seiten werden bedarfsorientiert gerendert und ihre WPF-Container virtualisiert.
- WPF `BitmapImage` decodiert Standard-Bildformate in voller Quellauflösung; SkiaSharp dekodiert WebP in ein WPF-Bitmap.
- Einstellungen liegen unter `%LOCALAPPDATA%\Floaty\settings.json`.
- Das Projekt zielt auf `win-x64`, Self-contained und Single-File. Native Bibliotheken werden beim Start aus der gebündelten EXE extrahiert.

## Bauen und testen

Voraussetzung ist das .NET 10 SDK auf Windows 10/11.
Das Programmsymbol liegt unter `Resources\Icons\Floaty.ico` und wird beim Build in die EXE eingebettet.

```powershell
dotnet test .\Floaty.sln
dotnet build .\Floaty.csproj -c Release
dotnet publish .\Floaty.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\publish
```

## Installer

Inno Setup 6 installieren und zuerst die EXE veröffentlichen. Danach aus dem Projektverzeichnis ausführen:

```powershell
ISCC.exe .\Installer\Floaty.iss
```

Der Installer wird unter `Installer\Output\Floaty-Setup.exe` erstellt. Dateitypen werden für den aktuellen Benutzer unter „Öffnen mit“ registriert; die Standardanwendung wird nicht überschrieben. Der Uninstaller entfernt die durch Floaty angelegten ProgIDs, OpenWith-Einträge und Anwendungskapazitäten.

## Tastatur

- `Ctrl+O`: Dateien öffnen (Mehrfachauswahl)
- `Ctrl+W`: aktiven Tab schließen
- `Ctrl+Shift+W`: alle Tabs schließen
- `Ctrl+C`: PDF-Auswahl bzw. aktuelle PDF-Seite oder sichtbares Bild kopieren
- `Ctrl+Shift+C`: sichtbaren Viewer-Inhalt kopieren
- `Ctrl+Shift+S`: Bereichsauswahl starten
- `Esc`: Bereichsauswahl abbrechen

