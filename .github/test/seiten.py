"""Rauchtest im CI: ruft alle Seiten auf (Desktop und Handy), setzt Filter auf den Zeitraum der Testdaten,
prüft Status, Fehlermeldungen und JavaScript-Fehler, legt in „Einstellungen“ eine Maschine an und speichert Bildschirmfotos."""
import sys
from playwright.sync_api import sync_playwright

BASIS = "http://localhost:5000"
fehler = []

def pruefe(seite, name):
    if seite.locator(".alert-danger").count() > 0:
        fehler.append(f"{name}: Fehlermeldung – {seite.locator('.alert-danger').first.inner_text()}")

def monatsfilter(seite, monat, jahr, zeitraum):
    seite.select_option("#bisMonat", str(monat))
    seite.select_option("#bisJahr", str(jahr))
    seite.select_option("#zeitraumMonate", str(zeitraum))
    seite.evaluate("window.monatSetzen && monatSetzen()")
    with seite.expect_navigation():
        seite.locator("#bisMonat").evaluate("e => HTMLFormElement.prototype.submit.call(e.form)")

def datumsfilter(seite, von, bis):
    seite.evaluate(f"""() => {{ const f = document.querySelector('form.filter-karte');
        f.querySelector('[name=DatumVon]').value = '{von}'; f.querySelector('[name=DatumBis]').value = '{bis}';
        HTMLFormElement.prototype.submit.call(f); }}""")
    seite.wait_for_load_state()

with sync_playwright() as p:
    browser = p.chromium.launch()
    for breite, kennung in [(1440, "desktop"), (390, "handy")]:
        kontext = browser.new_context(viewport={"width": breite, "height": 900}, locale="de-DE")
        seite = kontext.new_page()
        seite.on("pageerror", lambda e, k=kennung: fehler.append(f"{k} JS-Fehler: {e}"))

        def besuche(pfad, name, filter=None):
            antwort = seite.goto(BASIS + pfad)
            if antwort is None or antwort.status != 200:
                fehler.append(f"{kennung} {name}: HTTP {antwort.status if antwort else '?'}")
                return
            if filter: filter()
            seite.wait_for_timeout(800)
            pruefe(seite, f"{kennung} {name}")
            breite_seite = seite.evaluate("document.documentElement.scrollWidth")
            if breite_seite > breite + 2:
                fehler.append(f"{kennung} {name}: Seite breiter als Bildschirm ({breite_seite}px)")
            seite.screenshot(path=f"bilder/{kennung}-{name}.png", full_page=True)

        besuche("/", "uebersicht")
        besuche("/Produktion", "produktion-1monat", lambda: monatsfilter(seite, 3, 2025, 1))
        besuche("/Produktion", "produktion-3monate", lambda: monatsfilter(seite, 5, 2025, 3))
        besuche("/Energie", "energie-3monate", lambda: monatsfilter(seite, 5, 2025, 3))
        besuche("/TemperaturDaten", "temperatur-alles", lambda: datumsfilter(seite, "2023-01-01", "2026-12-31"))
        besuche("/LeistungsDaten", "leistung", lambda: datumsfilter(seite, "2025-03-01", "2025-03-07"))
        for pfad, name in [("/Abzugsdaten", "abzug"), ("/ZustandsDaten", "zustaende"), ("/StoerungsDaten", "stoerungen"),
                           ("/AlarmDaten", "alarme"), ("/Haeufigkeit", "haeufigkeit"), ("/Planung", "planung"),
                           ("/Einstellungen", "einstellungen"), ("/health?db=1", "health")]:
            besuche(pfad, name)

        if kennung == "desktop":
            # Einstellungen: freischalten, neue Maschine und Programm anlegen
            seite.goto(BASIS + "/Einstellungen")
            seite.fill("#passwort", "test")
            with seite.expect_navigation():
                seite.locator("form[action*=Anmelden] button[type=submit]").click()
            seite.fill("input[name=bezeichnung]", "Maschine-03")
            seite.fill("input[name=ipAdresse]", "192.168.0.13")
            with seite.expect_navigation():
                seite.locator("#maschine-formular button[type=submit]").click()
            pruefe(seite, "einstellungen-maschine")
            if "Maschine-03" not in seite.content():
                fehler.append("Einstellungen: neue Maschine erscheint nicht")
            seite.goto(BASIS + "/Einstellungen?maschine=3")
            seite.fill("input[name=prnummer]", "7")
            seite.fill("input[name=name]", "TESTPROGRAMM")
            seite.fill("input[name=sollSiegel]", "150")
            with seite.expect_navigation():
                seite.locator("#programm-formular button[type=submit]").click()
            pruefe(seite, "einstellungen-programm")
            if "TESTPROGRAMM" not in seite.content():
                fehler.append("Einstellungen: neues Programm erscheint nicht")
            seite.screenshot(path="bilder/desktop-einstellungen-nachher.png", full_page=True)
            seite.goto(BASIS + "/")
            if "Maschine-03" not in seite.content():
                fehler.append("Übersicht: neue aktive Maschine fehlt")
            seite.screenshot(path="bilder/desktop-uebersicht-mit-maschine-03.png", full_page=True)
        kontext.close()
    browser.close()

print("\n".join(fehler) if fehler else "Alle Seiten OK")
sys.exit(1 if fehler else 0)
