# Corporate Identity: Document Scan Bridge

Stand: 2026-12-27. Quelle: vom Nutzer bereitgestellte Corporate-Identity- und Corporate-Design-Vorlage für die Document Management Bridge (Übersichtsgrafiken mit App-Icon, Logo-System, Farbpalette, Typografie, Bildsprache und Anwendungsbeispielen). Die beiden Originalvorlagen liegen unter `docs/brand/images/`; die Werte sind zusätzlich hier als Textbeschreibung aufgeführt.

## Vorlagen

Die vom Nutzer bereitgestellten Originalbilder (JPEG) sind unverändert abgelegt:

- `images/document-scan-bridge-app-icon.jpg` – primäres App-Icon, 1024 × 1024
- `images/document-scan-bridge-corporate-identity-guide.jpg` – Corporate Identity & Corporate Design Guide, 864 × 1152

![Document Scan Bridge App-Icon](images/document-scan-bridge-app-icon.jpg)

![Document Scan Bridge Corporate Identity Guide](images/document-scan-bridge-corporate-identity-guide.jpg)

## Marke und Namensführung

- **Markenname:** Document Scan Bridge
- **Wordmarke:** `document scan bridge` in Kleinbuchstaben, zweizeilig als „document“ / „scan bridge“ gesetzt
- **Kurzname / PWA-Kurzname:** Scan Bridge
- **Kontext:** Self-hosted Scan-Workflow, der Dokumente über eine Brücke von Scanner und Papier zu Paperless-ngx bringt

## App-Icon und Logo

### Primary App Icon

- Grundform: abgerundetes Quadrat in **Bridge Deep Navy** (`#0F172A`)
- Motiv: ein weißes Dokument mit umgeklappter Ecke in der Mitte, darüber eine leuchtende horizontale Scannerlinie in **Scan Cyan** (`#06B6D4`)
- Davor: weiße Brückenbögen mit innerem Bogen in **Scan Cyan**, senkrechten Hängern, Sockellinien und zwei Punkten
- Stil: einfach, minimalistisch, ikonisch; flächige Formen mit dezentem Leuchten an der Scannerlinie

### Logo-System

- Kombination aus App-Icon und zweizeiliger Wordmarke `document scan bridge`
- Varianten: heller Hintergrund mit dunkler Wortmarke, dunkler Hintergrund mit heller Wortmarke, Outline-Variante mit Rahmen
- Favicon und Monochrome Marks: vereinfachtes Icon-Quadrat sowie rein monochrome Brückenmarke ohne Farbverlauf

### Umsetzung in der App

- `src/PaperlessScanBridge.Web/Components/BrandMark.razor`: eingebettete SVG-Marke für Sidebar und Kopfzeile
- `src/PaperlessScanBridge.Web/wwwroot/icons/scan-bridge.svg`: eigenständiges SVG für Favicon und Browser
- `src/PaperlessScanBridge.Web/wwwroot/icons/scan-bridge-192.png` und `scan-bridge-512.png`: PWA-Icons mit abgerundetem Quadrat
- `src/PaperlessScanBridge.Web/wwwroot/icons/scan-bridge-180.png`: Apple-Touch-Icon mit vollflächigem Navy-Hintergrund und Maskierungsreserve
- `src/PaperlessScanBridge.Web/wwwroot/icons/scan-bridge-maskable-512.png`: maskierbares PWA-Icon mit vollflächigem Hintergrund und Motiv innerhalb der zentralen Safe Area

## Farbpalette

| Name | Hex | Rolle laut Vorlage | Verwendung in der App |
| --- | --- | --- | --- |
| Bridge Deep Navy | `#0F172A` | Primary, authoritative, trustworthy | Primärtext, Sidebar, primäre Aktionen, `theme_color`, Meta-Tags |
| Scan Cyan | `#06B6D4` | Energetic scan line & digital bridge accent | Scannerlinie im Logo, Fokusringe, aktive Navigation, Workflow-Akzent, Eyebrow-Linie |
| Paperless Teal | `#0D9488` | API connection & paperless-ngx nod | Erfolgsstatus, Paperless-/API-Akzente, Formular- und Linkakzente |
| Paper White | `#F8FAFC` | Clean background & paper contrast | Seitenhintergrund, Karten, helle Schrift auf Navy |
| Accent Amber | `#F59E0B` | Status & UI accent | Warnungen und ausstehende Nutzerentscheidungen |
| Accent Coral | `#F43F5E` | Status & UI accent | Fehler, blockierte Zustände, destruktive Aktionen |

### Abgeleitete, kontrastgeprüfte UI-Töne

Für kleine Texte auf hellem Hintergrund werden dunklere Töne derselben Farbfamilien verwendet, damit die WCAG-AA-Kontraste eingehalten werden. Die sechs Markenfarben aus der Vorlage bleiben die verbindlichen Grundwerte.

- `--brand-cyan-strong: #0E7490` für Eyebrow- und Akzenttext auf Paper White
- `--brand-teal-strong: #0F766E` für Links und kleinen Erfolgs-/Paperless-Text
- `--brand-navy-700: #1E293B` für Hover- und Zwischenzustände
- `--brand-coral-strong: #E11D48` für Coral-Schaltflächen mit weißer Schrift und starke Fehlerakzente
- `--brand-paper-white` bleibt `#F8FAFC`, Kartenflächen bleiben reinweiß (`#FFFFFF`)
- Statusflächen: Teal `#CCFBF1` / `#115E59`, Amber `#FEF3C7` / `#92400E`, Coral `#FFE4E6` / `#9F1239`

## Typografie

- **Schriftfamilie:** Inter / Geometric Sans
- **Zeichensatz der Vorlage:** `Aa Bb Cc Dd Ee Ff Gg Hh Ii Jj Kk Ll Mm Nn Oo Pp Qq Rr Ss Tt Uu Vv Ww Xx Yy Zz` und `0123456789`
- **Hierarchie:**

| Rolle | Schnitt | Hinweis |
| --- | --- | --- |
| Heading 1 | Inter 700–750 | enge Laufweite (`-0.025em`), klare Zeilenhöhe |
| Subtitle | Inter 600–700 | untergeordnete Überschrift oder Einleitung |
| Body text | Inter 400 | Zeilenhöhe ca. 1.5 |
| UI Label | Inter 600–700 | Buttons, Formularlabels, Navigation, Badges |

- **Umsetzung:** Inter als Variable Font (Gewichte 400–800) selbst gehostet unter `src/PaperlessScanBridge.Web/wwwroot/fonts/` für Latin und Latin Extended; Lizenz in `OFL.txt`. Fallback: `Helvetica Neue`, `Arial`, `sans-serif`.
- Keine externen Font-CDNs; die Schrift wird mit der Anwendung ausgeliefert.

## Graphic Motifs & Visual Language

| Motiv | Beschreibung | Einsatz in der App |
| --- | --- | --- |
| Scanner beam | horizontale Scan-Cyan-Linie zwischen Eckklammern | Scannerlinie im Icon, Eyebrow-Akzent, Fokusringe, aktiver Workflow-Schritt, Navigation „Scan“ |
| Bridge arch | Brückenbogen mit Hängern als Verbindung zwischen Dokument und Ziel | zentrales Logo- und Icon-Motiv |
| Paperless API sync | zwei kreisende Pfeile für Synchronisation | Paperless-Bereiche, Erfolgs- und Verbindungsstatus |
| Document sheet | Dokumentblatt mit umgeklappter Ecke | Dokument-, Seiten- und PDF-Kontext |
| WiFi connection | Funkbögen mit Punkt | Status-/Netzwerkdiagnose und Scanner-Suche |

## Anwendung in der Oberfläche

- **App-Shell:** Bridge Deep Navy als Sidebar-Hintergrund; Paper White als Seitenhintergrund; weiße Karten mit dezenten Rahmen; abgerundete Ecken.
- **Navigation:** inaktive Einträge in hellem Grau auf Navy, aktiver Eintrag in Scan Cyan mit Navy-Schrift und Navy-Symbol; Motive als Inline-SVG.
- **Primäraktionen:** Bridge Deep Navy mit Paper-White-Schrift; Fokusringe in Scan Cyan. Outline-Varianten in Navy.
- **Statusfarben:** Paperless Teal für Erfolg, Accent Amber für Warnungen, Accent Coral für Fehler; Status wird immer zusätzlich über Text oder Symbol kommuniziert, nie nur über Farbe.
- **PWA und Browser:** `theme_color` `#0F172A`, `background_color` `#F8FAFC`, Anzeigename standardmäßig `Document Scan Bridge`, Kurzname standardmäßig `Scan Bridge`; Favicon und Apple-Touch-Icon entsprechend der Marke. Abweichende Namen (zum Beispiel `Scan Bridge Dev`) werden über `APP_NAME` und optional `APP_SHORT_NAME` gesetzt.
- **Barrierefreiheit:** Bedienziele mindestens 44 × 44 px, sichtbare Fokusindikatoren, Kontraste für Text und Zustände geprüft; die Markenfarben werden für Flächen und Akzente eingesetzt, dunklere abgeleitete Töne für kleinen Fließtext.

## Offene Punkte

- Die Originalvorlagen liegen als Raster-JPEG vor; editierbare Design-Masterdateien (z. B. Vektor-Original) lagen nicht bei. SVG-Marke und PNG-Icons wurden anhand der beschriebenen Werte neu erstellt.
- Eine vollständige visuelle Abnahme auf realen Mobil- und Desktop-Browsern sowie die Prüfung der Icon-Darstellung auf iOS/Android steht aus.
