# Assembler le trailer

Les clips viennent du menu `Tools/Harmont/Trailer/Record Trailer` : `Builds/Trailer/P0N_Nom.mp4`, 1920 × 1080, 30 images/s, son compris.
Il faut `ffmpeg` et `ffprobe` dans le PATH. Les commandes sont en PowerShell, à lancer depuis `Builds/Trailer/` :

```powershell
cd "Builds/Trailer"
```

## 1. Contrôler les clips

Durées attendues : P01 5 s, P02 5 s, P03 6 s, P04 3 s, P05 6 s, P06 10 s. Chaque clip doit avoir une ligne `video` et une ligne `audio`.

```powershell
Get-ChildItem P0*.mp4 | ForEach-Object { $_.Name; ffprobe -v error -show_entries stream=codec_type,codec_name,duration -of csv=p=0 $_.FullName }
```

## 2. Mettre bout à bout

Les clips sont réencodés : l'AAC de chaque clip a une amorce, une simple copie décalerait peu à peu le son.

```powershell
ffmpeg -y -i P01_Rue.mp4 -i P02_Bar.mp4 -i P03_Boulon.mp4 -i P04_Fils.mp4 -i P05_Visiteur.mp4 -i P06_Revelation.mp4 -filter_complex "[0:v][0:a][1:v][1:a][2:v][2:a][3:v][3:a][4:v][4:a][5:v][5:a]concat=n=6:v=1:a=1[v][a]" -map "[v]" -map "[a]" -r 30 -c:v libx264 -preset slow -crf 14 -pix_fmt yuv420p -c:a aac -b:a 320k -ar 48000 trailer_sans_musique.mp4
```

## 3. Ajouter la musique et exporter

Remplacer `musique.wav` par le fichier voulu (wav, mp3, ogg). Fondu d'entrée de 1 s, de sortie de 2 s (33 s à 35 s) ; `volume=0.6` règle la musique,
`volume=0.45` les sons des plans. Une musique trop courte est complétée par du silence, une trop longue est coupée à 35 s.

```powershell
ffmpeg -y -i trailer_sans_musique.mp4 -i musique.wav -filter_complex "[1:a]aresample=48000,apad,atrim=0:35,afade=t=in:st=0:d=1,afade=t=out:st=33:d=2,volume=0.6[m];[0:a]volume=0.45[s];[s][m]amix=inputs=2:duration=first:normalize=0,alimiter=limit=0.95:level=0[a]" -map 0:v -map "[a]" -t 35 -c:v libx264 -preset slow -crf 18 -profile:v high -pix_fmt yuv420p -c:a aac -b:a 256k -movflags +faststart trailer.mp4
```

Si les pistes `Music` des plans sont déjà remplies (`Audio/Trailer/Music/`), la musique est dans les clips : sauter le mixage et exporter directement.

```powershell
ffmpeg -y -i trailer_sans_musique.mp4 -c:v libx264 -preset slow -crf 18 -profile:v high -pix_fmt yuv420p -c:a copy -movflags +faststart trailer.mp4
```

## 4. Option : version verticale 9:16

L'image utile est en 2,39:1 (1920 × 804, bandes noires en haut et en bas) : on retire d'abord les bandes.

Image entière au centre, sur un fond agrandi et flou (rien n'est perdu) :

```powershell
ffmpeg -y -i trailer.mp4 -filter_complex "[0:v]crop=1920:800,split[a][b];[a]scale=-2:1920,crop=1080:1920,gblur=sigma=30,eq=brightness=-0.15[bg];[b]scale=1080:-2[fg];[bg][fg]overlay=(W-w)/2:(H-h)/2,setsar=1[v]" -map "[v]" -map 0:a -c:v libx264 -preset slow -crf 18 -pix_fmt yuv420p -c:a copy -movflags +faststart trailer_vertical.mp4
```

Ou recadrage plein écran, qui ne garde que le quart central de la largeur (titre du plan 6 coupé) :

```powershell
ffmpeg -y -i trailer.mp4 -vf "crop=1920:800,scale=-2:1920,crop=1080:1920,setsar=1" -c:v libx264 -preset slow -crf 18 -pix_fmt yuv420p -c:a copy -movflags +faststart trailer_vertical_recadre.mp4
```

## Autres formats de clips

- **WebM** (Éditeur sous Linux) : mêmes commandes, avec `.webm` à la place de `.mp4` pour les six clips.
- **PNG et WAV** (échec de l'encodeur, dossier `P0N_Nom/`) : refaire d'abord le clip, par exemple pour le plan 1 :

```powershell
ffmpeg -y -framerate 30 -i P01_Rue/P01_Rue_%04d.png -i P01_Rue/P01_Rue.wav -c:v libx264 -preset slow -crf 14 -pix_fmt yuv420p -c:a aac -b:a 320k -ar 48000 P01_Rue.mp4
```
