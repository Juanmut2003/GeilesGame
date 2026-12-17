# GeilesGame

Low-Poly-Weltraum-Cowboy-Spiel in Unity: Wiese mit Steinwesen, kaputtes Schmugglerschiff, Piratenhöhle mit Käpt'n Eisenbart,
Spiegelsee mit Fenn dem Fischer, Sternenkarte und Hyperraumreisen.

## Auf einem neuen Rechner öffnen

1. **Unity 2021.3.24f1** über den Unity Hub installieren (Installs → Install Editor → Archiv „2021.3.24f1“).
   Andere 2021.3-Versionen gehen meist auch, der Hub fragt dann nach einem Upgrade.
2. Repo klonen oder als ZIP herunterladen und entpacken:
   ```
   git clone https://github.com/Juanmut2003/GeilesGame.git
   ```
3. Unity Hub → **Projects → Add → Add project from disk** → den Ordner `GeilesGame` wählen.
4. Projekt öffnen. Der erste Start dauert ein paar Minuten (Unity baut den `Library`-Ordner neu auf).
5. Szene `Assets/Scenes/SampleScene` öffnen und **Play** drücken. Die ganze Welt wird beim Start per Code gebaut.

## Ordner

- `Assets/Scripts` – der komplette Spielcode
- `Assets/Resources` – Modelle (FBX), alles aus Blender-Skripten erzeugt
- `BlenderScripts` – Python-Skripte, die die Modelle in Blender bauen
- `Screenshots` – Bilder aus früheren Tests

## Steuerung

WASD laufen · Shift rennen · Leertaste springen · E benutzen · Maus zielen/schießen · Tab Inventar · M Karte · H Hilfe
