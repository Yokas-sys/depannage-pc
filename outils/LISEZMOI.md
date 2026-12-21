# Outils de génération

`parse.py` convertit les fichiers `.reg` de Win11Debloat (MIT) en opérations JSON,
`catalogue.py` produit `src/DepannagePC/Donnees/Debloat.json` (réglages classés par profil, explications en français).
Les chemins `/tmp/...` sont à adapter : `python3 parse.py <Win11Debloat>/Regfiles regs.json`, puis `python3 catalogue.py Debloat.json`.
