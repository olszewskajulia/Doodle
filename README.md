# Doodle — Cozy Creature Farm Sim (3D Desktop)

Przytulna gra symulacyjna 3D w Unity (C#, URP) o budowaniu zautomatyzowanej farmy z autonomicznymi stworkami, inspirowana *Palworld: Palfarm*, *Slime Rancher* / *Ooblets* oraz *Stardew Valley*.

Pełny dokument projektowy znajduje się w [`docs/GDD.md`](docs/GDD.md).

## Stos technologiczny

- **Silnik:** Unity `6000.2.7f2` (Universal Render Pipeline — URP `17.2.0`)
- **Platforma docelowa:** PC Desktop (Windows / macOS)
- **Kluczowe pakiety:**
  - `com.unity.render-pipelines.universal` (URP + Volume post-processing + własny toon/cel shader)
  - `com.unity.cinemachine` (`3.1.8`) — kamera z płynnym śledzeniem i lekkim kątem z góry
  - `com.unity.ai.navigation` (`2.0.9`) — nawigacja NavMesh dla autonomicznych stworków
  - `com.unity.inputsystem` (`1.14.2`) — obsługa klawiatury i myszy
  - `com.unity.ugui` (`2.0.0`, TextMeshPro) — stylowany HUD i ekrany shell
- **Wersjonowanie:** Git + Git LFS (`.glb`, `.fbx`, tekstury, audio)

## Aktualny etap: Faza 1 — Vertical Slice

- **Polana 3D:** stylizowana, ciepła polana z customowym shaderem toon (URP), gradientowym niebem i post-processingiem.
- **Siatka pól uprawnych (`FarmGrid` / `FarmPlot`):** cykl `Puste → Zaorane → Zasiane → Podlane → Dojrzałe`, czytelne etapy wzrostu roślin.
- **Autonomiczny stworek wodny (`Kroplik` i `Plusk` — `CreatureWorker` + `CreatureLlmBrain`):** porusza się po `NavMeshSurface`, wyszukuje suche zasiane grządki przez system rezerwacji zadań (`FarmTaskBoard`), podlewa je z efektem kropelek, animuje się proceduralnie, wyświetla ikonę stanu oraz dymki rozmów nad głową i obsługuje **hybrydowy mózg LLM KRAFTON Raon (`Raon-1-nano`)** z bezpiecznym fallbackiem offline.
- **Skrzynia na plony (`StorageChest`):** magazynowanie zebranych plonów z animacją lotu plonu i postępem celu Fazy 1.
- **Sterowanie:**
  - `WASD` / strzałki — poruszanie postacią
  - `E` / `Spacja` / Lewy przycisk myszy — interakcja z najbliższą grządką (oranie, siew, opcjonalne ręczne podlewanie, zbiór) lub złożenie plonów w skrzyni
  - `T` lub **kliknięcie na stworka** — otwarcie czatu / wydawanie poleceń w języku naturalnym (np. *"podlej lewą stronę"*, *"chodź za mną"*, *"odpocznij"*, *"brawo!"*)
  - `Esc` — zamknięcie czatu / pauza, głośność (`MusicVol` / `SFXVol`) oraz konfiguracja połączenia **Raon LLM**

## Integracja LLM KRAFTON Raon (`Raon-1-nano`)

Stworki łączą deterministyczną automatyzację farmy z opcjonalnym lokalnym lub zdalnym modelem **KRAFTON Raon-1-nano** (przez standardowe API OpenAI `/v1/chat/completions`, np. `llama-server`, Ollama lub LM Studio):

- **Konfiguracja w projekcie:** `Assets/Settings/RaonLlmConfig.asset` (domyślnie `http://127.0.0.1:8080/v1/chat/completions`, model `KRAFTON/Raon-1-nano-gguf:Q4_K_M`) oraz ustawienia na żywo w menu `ESC → Pauza`.
- **Szybkie uruchomienie lokalnego serwera:**
  ```powershell
  .\scripts\start-raon.ps1
  ```
- **Tryb offline:** jeśli serwer Raon nie działa, gra bezbłędnie przełącza się na lokalny parser intencji po polsku oraz deterministyczną maszynę stanów.

## Roadmapa

1. **Faza 1 (Vertical Slice):** Polana 3D, siatka upraw, autonomiczny stworek podlewający z rezerwacją zadań, skrzynia na plony.
2. **Faza 2:** Energia i głód stworków, legowisko, miska z karmą, pierwsza stacja przetwórcza, ekonomia nasion.
3. **Faza 3:** 3–4 gatunki stworków o różnych specjalizacjach, 4–5 typów roślin, bezkrwawe wabienie i oswajanie.
4. **Faza 4:** Cykl dnia/nocy, pogoda (deszcz), pełny zapis/odczyt gry i optymalizacja pod wydanie PC.
