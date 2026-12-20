# Game Design Document (GDD) — Cozy Creature Farm Sim (3D Desktop)

> **Gra symulacyjna 3D z autonomicznymi stworkami, automatyzacją gospodarstwa i budowaniem ekosystemu** — inspirowana zapowiedzią *Palworld: Palfarm*.

| Parametr | Wartość |
|---|---|
| **Gatunek** | Cozy Life / Farm Sim + Creature Automation |
| **Platforma** | PC Desktop (Windows / macOS) |
| **Widok i oprawa** | 3D (Stylized Low-Poly / Toon) |
| **Silnik i tryb pracy** | Unity 3D (C#, URP) • Solo Dev + AI Asset Pipeline |

---

## 1. Wizja gry (High Concept)

Gracz obejmuje opuszczoną, zaciszną polanę i zamienia ją w samowystarczalne, tętniące życiem gospodarstwo. Kluczową różnicą względem klasycznych symulatorów farmy jest rola towarzyszących graczowi stworków: zamiast wykonywać każdą powtarzalną czynność ręcznie, gracz projektuje układ farmy, dobiera odpowiednie gatunki stworków i organizuje im pracę tak, aby z czasem stworzyć zgrany, zautomatyzowany ekosystem.

> **Główne założenie projektowe:** Radość płynie z obserwowania żywego świata, w którym własnoręcznie zaprojektowana organizacja pracy stworków zdejmuje z gracza żmudne klikanie i otwiera drogę do odkrywania rzadszych gatunków, nowych upraw i rozbudowy osady.

---

## 2. Inspiracje i punkty odniesienia

Projekt czerpie z najlepszych elementów kilku sprawdzonych nurtów, przy jednoczesnym świadomym ograniczeniu skali pod realizację przez jedną osobę:

| Źródło inspiracji | Co bierzemy do projektu | Co świadomie odrzucamy (scope solo) |
|---|---|---|
| **Palworld: Palfarm** | Stworki jako pełnoprawni pracownicy farmy (podlewanie, zbiory, transport, rzemiosło), przytulna atmosfera, wyraźna specjalizacja gatunków i dbanie o ich dobrostan. | Rozbudowana walka, broń palna, wielkie otwarte kontynenty oraz złożony tryb wieloosobowy na start. |
| **Slime Rancher / Ooblets** | Czytelna, sympatyczna stylistyka 3D z wyrazistymi sylwetkami stworków, satysfakcjonująca fizyka/animacja przedmiotów i relaksujące tempo bez presji porażki. | Skomplikowane minigry taneczne czy wielowarstwowe drzewka fabularne z dziesiątkami NPC. |
| **Stardew Valley / Factorio (light)** | Poczucie progresu dzień po dniu, pory roku/pogoda wpływające na uprawy oraz satysfakcja z łączenia prostych stacji w łańcuchy produkcyjne. | Rygorystyczny zegar wymuszający powrót do łóżka o konkretnej godzinie (brak kar za eksplorację lub planowanie). |

---

## 3. Główna pętla rozgrywki (Core Gameplay Loop)

Rozgrywka opiera się na dwóch zazębiających się pętlach — krótkiej (minutowej) oraz długoterminowej (rozwoju całej farmy):

1. **Przygotowanie i siew:** Gracz wyznacza grządki na siatce polany, dobiera nasiona i planuje rozmieszczenie skrzyń oraz stacji przetwórczych.
2. **Delegowanie pracy stworkom:** Przypisane stworki samodzielnie wyszukują zadania zgodne ze swoimi zdolnościami — podlewają suche grządki, zbierają dojrzałe plony i zanoszą je do magazynu.
3. **Przetwarzanie i opieka:** Zebrane plony trafiają do prostych stacji (np. kuchnia, młyn, warsztat), gdzie powstaje karma regenerująca energię stworków, ulepszenia narzędzi oraz przysmaki.
4. **Wabienie i oswajanie nowych gatunków:** Odpowiednio rozwinięta farma (konkretne rośliny, ozdoby siedliskowe, przygotowane przysmaki) przyciąga na obrzeża polany dzikie stworki, które można oswoić i włączyć do zespołu.

---

## 4. Filary mechaniki i systemów gry

### 4.1. Stworki jako autonomiczni pracownicy
Każdy gatunek stworka posiada czytelny zestaw predyspozycji (np. poziom umiejętności w kategoriach: *Podlewanie*, *Zbiory*, *Transport*, *Rzemiosło*), własną pulę energii oraz proste potrzeby (głód i odpoczynek). Zamiast ręcznego mikrozarządzania każdym ruchem, stworki działają w oparciu o system priorytetów i rezerwacji celów — dzięki temu dwa stworki nie biegną jednocześnie do tej samej grządki, a po wyczerpaniu energii same udają się do legowiska lub miski z karmą.

### 4.2. Siatka farmy i cykl życia roślin
Teren uprawny zorganizowany jest w oparciu o czytelną siatkę 3D. Każde pole przechodzi przez kolejne stany: `puste → zaorane → zasiane → podlane → gotowe do zbioru`. System pogody (np. deszcz automatycznie nawadniający grządki) oraz synergie między gatunkami (np. stworek typu roślinnego przyspieszający wzrost sąsiednich upraw) nagradzają przemyślane rozplanowanie przestrzeni.

### 4.3. Łańcuchy produkcji i ekonomia
Surowe plony pełnią podwójną rolę: można je sprzedawać w punkcie wymiany za walutę na nowe nasiona i plany budowy, albo przetwarzać w stacjach rzemieślniczych. Przetworzone dobra dają znacznie wyższą wartość, pozwalają tworzyć lepszą karmę (wydłużającą czas pracy stworków) oraz odblokowują unikalne elementy rozbudowy polany.

### 4.4. Bezkrwawe oswajanie i ekosystem
W duchu *cozy game* zdobywanie nowych towarzyszy nie opiera się na walce, lecz na obserwacji i przygotowaniu środowiska. Różne gatunki pojawiają się o określonych porach dnia lub przy konkretnych uprawach. Gracz zdobywa ich zaufanie, podając ulubiony przysmak lub spełniając warunek siedliskowy na farmie.

---

## 5. Kierunek artystyczny i dźwiękowy

- **Styl wizualny:** Ciepłe, nasycone kolory, miękkie cienie i stylizowane modele *low-poly* z wyraźnymi proporcjami (duże głowy i czytelne detale u stworków, wyraźne różnice wizualne między etapami wzrostu roślin).
- **Czytelność w 3D:** Kamera izometryczna lub trzecioosobowa z lekkim kątem z góry, pozwalająca jednocześnie ogarnąć układ grządek i obserwować stworki w ruchu. Nad głowami stworków pojawiają się minimalne ikonki stanu (np. kropla wody, senność, serduszko).
- **Warstwa audio:** Spokojna muzyka akustyczna w tle, subtelne odgłosy natury (wiatr, ptaki, deszcz) oraz przyjemne, miękkie efekty dźwiękowe przy sadzeniu, podlewaniu, zbiorach i interakcji ze stworkami.

---

## 6. Pipeline produkcji solo z wykorzystaniem AI

| Typ zasobu | Sposób generowania | Standaryzacja pod Unity 3D |
|---|---|---|
| **Modele 3D (stworki, rośliny, stacje)** | Darmowe generatory 3D z tekstu lub obrazu (eksport do formatu `.glb`) przy użyciu spójnego opisu stylu. | Szybka obróbka w Blenderze: ustawienie punktu obrotu u podstawy (`Y = 0`) oraz redukcja nadmiarowych trójkątów. |
| **Animacje postaci** | Gotowe podstawowe ruchy z darmowych bibliotek lub proceduralna animacja w kodzie (kołysanie, podskoki, skala przy pracy). | Brak konieczności ręcznego rigowania każdego stworka na etapie prototypu — pełna spójność stylu *chibi/cozy*. |
| **Ikony UI i tekstury** | Generatory obrazów 2D (ikony przedmiotów, nasion) oraz renderowanie miniaturek bezpośrednio z modeli 3D w silniku. | Jednolita paleta barw i czytelne sylwetki w ekwipunku oraz na kartach stworków. |

---

## 7. Plan rozwoju projektu (Roadmap)

| Etap | Zakres prac | Kryterium ukończenia |
|---|---|---|
| **Faza 1: Vertical Slice (Prototyp rdzenia)** | Mała polana 3D, siatka pól uprawnych (oranie, siew, podlewanie, zbiór), 1 gatunek stworka z nawigacją i rezerwacją zadań, 1 skrzynia na plony. | Stworek samodzielnie podlewa suche grządki, a gracz może zebrać i zmagazynować plon. |
| **Faza 2: Ekonomia i pętla opieki** | Dodanie paska energii i głodu stworków, legowiska, miski z karmą, 1 stacji przetwórczej (plon → karma) oraz prostego systemu sprzedaży i zakupu nasion. | Zamknięta pętla: plon zasila stworki i pozwala rozwijać kolejne grządki. |
| **Faza 3: Różnorodność i oswajanie** | Wprowadzenie 3–4 gatunków stworków o różnych specjalizacjach (podlewanie, zbiory, transport), 4–5 typów roślin oraz mechaniki wabienia dzikich stworków. | Gracz może skompletować zespół stworków automatyzujący większość prac na farmie. |
| **Faza 4: Szlif (Polish) i wydanie** | Cykl dnia i nocy, pogoda (deszcz), dźwięki, dopracowane UI, system zapisu/odczytu stanu gry oraz optymalizacja pod wydanie PC. | Stabilny, grywalny build desktopowy gotowy do publikacji (np. na itch.io lub Steam). |
