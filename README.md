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
- **Autonomiczny stworek wodny (`Kroplik` — `CreatureWorker` + `CreatureLlmBrain`):** porusza się po `NavMeshSurface`, ma żywą energię, nastrój i więź z graczem, sam podlewa suche zasiane grządki, spontanicznie myśli w tle i wykonuje zaawansowane polecenia z rozmowy (`water_nearest`, `water_all`, `water_plot`, `follow_player`, `goto_chest`, `goto_guide`, `rest`, `celebrate`).
- **Interaktywny NPC-Przewodnik (`Przewodnik Bartek` — `TutorialNpcBrain`):** stoi przy wejściu na polanę ze złotym znacznikiem samouczka — podejdź do niego i zadaj dowolne pytanie o sterowanie, uprawę, skrzynię lub polecenia dla Kroplika (zna Twój aktualny postęp w grze!).
- **Skrzynia na plony (`StorageChest`):** magazynowanie zebranych plonów z animacją lotu plonu i postępem celu Fazy 1.
- **Sterowanie:**
  - `WASD` / strzałki — poruszanie postacią
  - `E` / `Spacja` / Lewy przycisk myszy — interakcja z grządką, złożenie plonów w skrzyni lub **rozmowa, gdy stoisz blisko Kroplika albo Przewodnika Bartka**
  - `T` — otwarcie wieloturowego okna rozmowy, gdy stoisz blisko Kroplika lub Bartka
  - `Esc` — zamknięcie czatu / pauza, głośność (`MusicVol` / `SFXVol`) oraz status wbudowanego **Raon LLM**

## Wbudowany LLM KRAFTON Raon (`Raon-1-nano`)

Gra uruchamia **wbudowany** lokalny serwer `llama-server` (z gałęzi `krafton-ai/llama.cpp:raon-1-nano`) oraz model `KRAFTON/Raon-1-nano-gguf` bezpośrednio z `Assets/StreamingAssets/Raon/` (`EmbeddedRaonHost`) — gracz nie musi instalować żadnych zewnętrznych programów ani Ollamy!

- **Automatyczny start i zamykanie:** `EmbeddedRaonHost` startuje w tle na porcie `18080` przy uruchomieniu gry i czysto zamyka proces po wyjściu.
- **Świeży klon z GitHuba:** plik wagi GGUF (~2 GB) i binaria `llama-server` są wykluczone w `.gitignore` — aby pobrać/zbudować paczkę `StreamingAssets/Raon/` na nowym komputerze, uruchom raz:
  ```powershell
  .\scripts\install-embedded-raon.ps1
  ```
- **Tryb awaryjny:** dopóki model się ładuje (lub na komputerze bez paczki `StreamingAssets/Raon/`), gra działa bezbłędnie w trybie lokalnego fallbacku po polsku.

## Roadmapa

1. **Faza 1 (Vertical Slice):** Polana 3D, siatka upraw, autonomiczny stworek podlewający z rezerwacją zadań, skrzynia na plony.
2. **Faza 2:** Energia i głód stworków, legowisko, miska z karmą, pierwsza stacja przetwórcza, ekonomia nasion.
3. **Faza 3:** 3–4 gatunki stworków o różnych specjalizacjach, 4–5 typów roślin, bezkrwawe wabienie i oswajanie.
4. **Faza 4:** Cykl dnia/nocy, pogoda (deszcz), pełny zapis/odczyt gry i optymalizacja pod wydanie PC.
