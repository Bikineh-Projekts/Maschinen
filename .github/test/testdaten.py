"""Erzeugt synthetische Leistungsdaten (Zählerstände) für den CI-Test: Maschine 1 und 2,
Werktage 17.02.–08.05.2025 (gleicher Zeitraum wie die Temperaturdaten der Masterarbeit).
Ausgabe: CSV für COPY "Leistungsdaten"(Timestamp, MaschinenId, PRnummer, Tagestaktzaehler, Packungszaeler, Maschinentakte)."""
import csv, random, sys
from datetime import datetime, timedelta

random.seed(7)
programme = {1: [1, 2, 3, 12, 13, 75], 2: [3, 5, 10]}
packungen_je_takt = {1: 9, 2: 6}
w = csv.writer(sys.stdout)
tag = datetime(2025, 2, 17)
stand = {1: [0, 0], 2: [0, 0]}
while tag <= datetime(2025, 5, 8):
    if tag.weekday() < 5:
        for m in (1, 2):
            t = tag.replace(hour=6) + timedelta(minutes=random.randint(0, 20))
            ende = tag.replace(hour=14, minute=random.randint(0, 40))
            tagestakte = 0
            while t < ende:
                pr = random.choice(programme[m])
                lauf_ende = min(ende, t + timedelta(minutes=random.randint(45, 180)))
                while t < lauf_ende:
                    if tag.replace(hour=12) <= t < tag.replace(hour=12, minute=35):
                        t = tag.replace(hour=12, minute=35)   # Mittagspause
                        continue
                    takte = random.randint(1, 3)
                    stand[m][0] += takte
                    stand[m][1] += takte * packungen_je_takt[m]
                    tagestakte += takte
                    w.writerow([t.strftime("%Y-%m-%d %H:%M:%S"), m, pr, tagestakte, stand[m][1], stand[m][0]])
                    t += timedelta(seconds=random.randint(20, 40))
                t += timedelta(minutes=random.randint(5, 25))   # Umrüsten
    tag += timedelta(days=1)
