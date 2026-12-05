# Makros in G502 Hub – Anleitung

## 1. Was ist ein Makro?

Ein Makro ist eine Folge von Aktionen, die auf **einen** Tastendruck der Maus abläuft: Tasten,
Text, Mausklicks, Scrollen, Medientasten und Pausen dazwischen.

Beispiele:

| Makro | Schritte |
|---|---|
| Kopieren + Einfügen | Strg + C · Warten 100 ms · Strg + V |
| E-Mail-Signatur | Text „Viele Grüße, Max“ |
| Doppelklick | Linksklick · Warten 50 ms · Linksklick |
| Lautstärke stumm | Medientaste „Stumm“ |

---

## 2. Schnellstart in 4 Schritten

1. **Links „MAKROS“** in der Leiste öffnen → **„+ Neues Makro“**.
2. Oben den **Namen** eintragen (Enter übernimmt).
3. **Schritte hinzufügen** (rechts): z. B. bei **TEXT** „Hallo“ eintippen und **+** klicken.
   Oder **● Aufnehmen** klicken, ins Feld darunter tippen und **■ Aufnahme beenden**.
4. **Zuweisen:** Links **ZUWEISUNG** → auf der Maus-Zeichnung eine Taste anklicken
   (z. B. **G9**) → Reiter **MAKROS** → das Makro anklicken. Fertig – Taste drücken.

Alles wird sofort gespeichert; es gibt keinen Speichern-Knopf.

---

## 3. „Auf der Maus“ oder „Von der App“?

Das wählst du im Editor unter **AUSFÜHRUNG**.

| | **Auf der Maus** | **Von der App** |
|---|---|---|
| Wo läuft es? | in der Maus selbst | G502 Hub führt es aus |
| Ohne laufende App? | **ja**, an jedem PC | nein – die App muss laufen (Infobereich reicht) |
| Text | mit den Tasten deines aktuellen Layouts (QWERTZ …); Zeichen, die dein Layout nicht tippen kann (z. B. Emoji), gehen nicht | jedes Zeichen, in jedem Layout |
| Wiederholen, Ein/Aus, Halten | nein, nur einmal abspielen | ja (siehe Abschnitt 6) |
| Speicherplatz | begrenzt (siehe Abschnitt 9) | unbegrenzt |

**Faustregel:** Für feste Abläufe, die überall funktionieren sollen → *Auf der Maus*.
Für Text mit Sonderzeichen, Wiederholungen oder Umschalter → *Von der App*.

---

## 4. Die Schritte im Detail

| Schritt | Wo im Editor | Was passiert |
|---|---|---|
| **Taste** | über **● Aufnehmen** | drückt eine Taste oder Kombination (z. B. Strg + Umschalt + T) und hält sie die aufgenommene Zeit lang |
| **Text** | **TEXT** → Text eingeben → **+** | tippt den Text Zeichen für Zeichen; ein Zeilenumbruch drückt Enter |
| **Warten** | **WARTEN** → Millisekunden → **+** | Pause; 1000 ms = 1 Sekunde |
| **Mausklick** | **MAUS** → Links / Rechts / Mitte / Zurück / Vor | klickt einmal (40 ms gehalten) |
| **Scrollen** | **MAUS** → Rad ↑ / Rad ↓ | eine Raste scrollen |
| **Medientaste** | **MEDIEN** → z. B. Play/Pause, Lauter, Rechner | wie die Medientasten einer Tastatur |

In der Schrittliste:

- **↑ / ↓** verschiebt einen Schritt nach oben oder unten.
- **✕** entfernt ihn.
- Die Nummer links zeigt die Reihenfolge, in der die Schritte ablaufen.

---

## 5. Aufnehmen

1. **● Aufnehmen** klicken – darunter erscheint ein Feld, das den Fokus bekommt.
2. Tippen, als würdest du normal schreiben. Aufgezeichnet werden:
   - jede Taste mit ihrer **Haltedauer**,
   - Kombinationen mit Strg, Umschalt, Alt, AltGr und Win,
   - die **Pausen** zwischen den Tasten (alles über 15 ms).
3. **■ Aufnahme beenden** klicken.

Tipps:

- Die Pausen werden genau so übernommen, wie du getippt hast. Zu lange Pausen löschst du
  danach mit **✕** oder passt sie an, indem du sie löschst und über **WARTEN** neu einfügst.
- Mausklicks werden **nicht** aufgenommen – die fügst du über **MAUS** hinzu.
- Während der Aufnahme reagiert das Feld nicht auf die Tasten (es tippt nichts), es zeichnet nur auf.

---

## 6. Wiederholung (nur „Von der App“)

| Modus | Verhalten | Beispiel |
|---|---|---|
| **Einmal** | jeder Druck spielt das Makro einmal ab | Signatur einfügen |
| **Solange gehalten** | wiederholt, solange die Maustaste gedrückt ist, und stoppt beim Loslassen | Schnellfeuer: Linksklick · Warten 40 ms |
| **Ein/Aus** | erster Druck startet die Endlos-Wiederholung, der nächste stoppt sie | Auto-Klicker |
| **Halten umschalten** | erster Druck **hält** alle Tasten/Klicks des Makros gedrückt, der nächste lässt los | „W“ dauerhaft halten (Auto-Laufen), Linksklick halten zum Ziehen |

Bei *Halten umschalten* zählen nur Tasten, Klicks und Medientasten des Makros; Text, Pausen und
Scrollen werden dabei ignoriert.

Sicherheit: Beim Beenden der App, beim Abstecken der Maus und beim Stoppen eines Makros wird
alles, was das Makro gedrückt hält, **automatisch losgelassen**.

---

## 7. Ein Makro einer Taste zuweisen

1. Links **ZUWEISUNG** öffnen.
2. Auf der Maus-Zeichnung die Taste anklicken – oder die Taste **auf der echten Maus drücken**
   (bei G4–G9 und Tilt wird sie direkt ausgewählt).
3. Oben **PRIMÄR** oder **G-SHIFT** wählen:
   - **Primär:** die normale Belegung.
   - **G-Shift:** die zweite Belegung, die gilt, solange du die G-Shift-Taste hältst
     (die musst du vorher unter *Primär* einer Taste zuweisen). So verlierst du keine normale Funktion.
4. Reiter **MAKROS** → das gewünschte Makro anklicken.

Danach zeigt die Zeichnung an der Taste den Makronamen, z. B. „G9 · Signatur“.

**Was dabei passiert:**

- *Auf der Maus:* Das Makro wird in den Makrospeicher der Maus geschrieben (ein paar Hundert
  Millisekunden), danach wird das Profil gespeichert.
- *Von der App:* Die Taste wird in der Maus stummgeschaltet (sie sendet selbst nichts mehr),
  und G502 Hub führt beim Drücken das Makro aus.

**Makro wieder entfernen:** Die Taste anklicken und eine andere Aktion wählen, oder **Standard**
(Werksbelegung) bzw. **Deaktivieren** klicken.

---

## 8. Ein Makro ändern

- **„Von der App“-Makros:** Änderungen gelten **sofort** – die App liest beim Drücken immer die
  aktuelle Fassung.
- **„Auf der Maus“-Makros:** In der Maus liegt eine **Kopie**. Nach einer Änderung das Makro unter
  *Zuweisungen › MAKROS* **noch einmal derselben Taste zuweisen**, damit die neue Fassung in die
  Maus geschrieben wird. Der Speicher der alten Fassung wird dabei automatisch wieder frei.
- **Makro löschen** (im Editor oben **Löschen**): entfernt es aus der Liste. Tasten mit einer
  „Auf der Maus“-Kopie behalten diese, bis du ihnen etwas anderes zuweist.

---

## 9. Grenzen und Tipps

- **Speicher in der Maus:** 10 Bereiche zu je 253 Byte (Sektoren 6–15), gemeinsam für alle 5 Profile.
  Ein Tastendruck braucht etwa 9 Byte → rund **25 Tastendrücke pro Bereich**; längere Makros
  belegen automatisch mehrere Bereiche. Text braucht pro Zeichen etwa 12 Byte.
  Ist alles voll, meldet die App „Kein freier Makrospeicher mehr“ – dann Makros von Tasten
  entfernen oder lange Makros auf „Von der App“ umstellen.
- **Die linke Maustaste ist geschützt:** Auf der normalen Ebene bleibt sie immer Linksklick – sonst
  wäre die Maus nicht mehr bedienbar. Rechts- und Mittelklick lassen sich ersetzen, die App fragt aber
  vorher nach. Findet die App beim Verbinden ein Profil ohne Linksklick auf der linken Taste (z. B. aus
  einem Import), repariert sie es automatisch. Am besten eignen sich G4–G9 oder die G-Shift-Ebene.
- **Spiele:** Manche Spiele werten Makros (vor allem Wiederholungen) als unerlaubte Hilfe.
  Die Regeln des jeweiligen Spiels beachten.
- **Text „Auf der Maus“** wird mit deinem **aktuellen** Tastaturlayout umgesetzt. Auf einem PC mit
  anderem Layout (z. B. US statt Deutsch) kommen andere Zeichen heraus (z ↔ y, Sonderzeichen).

---

## 10. Wenn etwas nicht klappt

| Problem | Lösung |
|---|---|
| „Von der App“-Makro tut nichts | Läuft G502 Hub (Symbol neben der Uhr)? Ist die Maus verbunden (grüner Punkt oben)? |
| Makro tippt falsche Zeichen | Bei „Auf der Maus“: Layout-Thema (Abschnitt 9) → auf „Von der App“ umstellen. |
| Fehlermeldung „lässt sich mit dem Tastaturlayout nicht als Taste tippen“ | Das Zeichen gibt es auf deinem Layout nicht als Taste → „Von der App“ nutzen. |
| Taste klickt nach dem Zuweisen gar nichts mehr | Bei „Von der App“ normal, solange die App nicht läuft. Sonst Taste anklicken → **Standard**. |
| Geändertes Makro läuft noch in alter Fassung | „Auf der Maus“: erneut zuweisen (Abschnitt 8). |
| Makro hört nicht auf (Ein/Aus) | Dieselbe Taste noch einmal drücken. Notfalls die App beenden – alles wird losgelassen. |
