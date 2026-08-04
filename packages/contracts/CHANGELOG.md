# Changelog du contrat HTTP

Toute rupture de compatibilité de `openapi.yaml` est listée ici (règles de contrat dans
`README.md` : « toute rupture ⇒ nouvelle version d'URL + entrée dans ce fichier »).

## 1.0.0 — 2026-08-03 (Phase 4)

Premier contrat versionné. Remplace l'API Flask non contractualisée
(`StenoseDetection_U-Net/flask_api.py`, endpoints `/api/health`, `/api/detect-stenosis`,
`/api/process-single`).

- `GET /api/v1/health`, `POST /api/v1/detect-stenosis` uniquement. `/api/process-single`
  n'a aucun consommateur (`apps/desktop` n'appelle encore aucun endpoint) : abandonné,
  pas migré — cohérent avec « deux endpoints, pas plus tant qu'un besoin réel n'est pas
  démontré ».
- `/api/detect-stenosis-center` (chemin DICOM fourni par le client, path traversal)
  n'a jamais existé dans ce service : déjà fermé en Phase 1.
- **`stenosis_heuristic_percent` reste l'heuristique en pixels**, pas NASCET/ECST.
  Champ nommé explicitement (`method: pixel_area_ratio_v1`), pas `stenosis_percent` nu,
  pour ne pas laisser croire à une valeur clinique. Décision d'arbitrage utilisateur
  (2026-08-03) : Objectif O2 (Phase 6, stretch) n'est pas tiré dans cette itération.

**Rupture prévue, non encore faite :** quand O2 sera implémenté, la réponse gagnera
`nascet_percent` / `ecst_percent` (mm, via `PixelSpacing`) et `stenosis_heuristic_percent`
sera soit retiré soit requalifié `_legacy`. Ce sera une v2 de endpoint ou un champ
additif documenté ici le jour où c'est fait — pas avant.
