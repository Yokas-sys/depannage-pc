# Outils de génération du catalogue

`parse.py` convertit les fichiers `.reg` de [Win11Debloat](https://github.com/Raphire/Win11Debloat) (MIT)
en opérations JSON, `catalogue.py` produit `src/DepannagePC/Donnees/Debloat.json` (réglages classés par
profil, explications en français, corrections de DépannagePC).

`regs.json` est la conversion versionnée, tirée de Win11Debloat au commit `ec862c442fb0` : la régénération
est reproductible sans rien télécharger.

```
python3 catalogue.py ../src/DepannagePC/Donnees/Debloat.json regs.json
```

Pour repartir d'une version plus récente de Win11Debloat :

```
git clone --depth 1 https://github.com/Raphire/Win11Debloat /tmp/w11
python3 parse.py /tmp/w11/Regfiles regs.json
python3 catalogue.py ../src/DepannagePC/Donnees/Debloat.json regs.json
```

Les tests (`tests/DepannagePC.Tests`) vérifient ensuite le catalogue : profils, types, liste noire d'applis.
