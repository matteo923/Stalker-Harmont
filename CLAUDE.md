# Stalker Harmont

Survival-horror TPS solo, Unity URP + Blender. Un ticket par chat (Sxx-Tyy).

## Stack relevée (S01)
- Unity 6000.7.0f1 (6.7 LTS)
- Rendu : URP 17.7.0 (Settings/PC_RPAsset + PC_Renderer, Mobile_RPAsset + Mobile_Renderer)
- Packages : inputsystem 6.7.0, render-pipelines.universal 17.7.0, ugui 2.7.0,
  cinemachine 6.7.0 (lignée 3.x, `Unity.Cinemachine`, core package), ai.navigation 2.0.17,
  visualeffectgraph 17.7.0, test-framework 1.9.0,
  ide.rider 3.0.40, ide.visualstudio 2.0.29, collab-proxy 2.15.0, modules intégrés
- Input : `activeInputHandler: 1` (nouvel Input System seul)

## Pilotage Editor (Unity CLI + com.unity.pipeline 1.1.0, pas de MCP)
- Ouvrir/attendre : `unity open .` puis `unity status --until-ready` ; `unity command editor set_auto_tick --enabled true`
- Compiler : `unity recompile` (erreurs listées, vide = OK)
- Console : `unity command console status` (groundTruth.consoleErrors = 0) ; `unity command console get --level error`
- Tests : `unity command test run --mode editor [--filter X]` (`test list` pour lister)
- Menu : `unity command editor invoke_menu --path "Tools/Harmont/..."`

## Blender (S05)
- Blender 5.3.1 (pas de 5.2 LTS installée) : `C:\Program Files\Blender Foundation\Blender 5.3\blender.exe`
- Sans interface : `& "<blender.exe>" --background --factory-startup --python-exit-code 1 --python <script.py>`
  (`--python-exit-code` avant `--python`, sinon une exception sort en 0)
- Conventions communes : `Blender/Scripts/harmont_common.py` (mètres, transformations appliquées,
  origine au sol, préfixes SM_, SK_, T_, M_)

## Code
- Namespace `Harmont.<Module>`.
- API Unity 6 uniquement : Input System, `Unity.Cinemachine`, `Rigidbody.linearVelocity`,
  `FindAnyObjectByType`, Render Graph. Pas d'API obsolète.
- Réglages dans des ScriptableObjects ; noms propres dans les données, jamais dans le code.
- Aucun état statique non réinitialisé (le réinitialiser via `RuntimeInitializeOnLoadMethod`).
- Les chemins de code sont relatifs à `Assets/_Project/`.

## Scènes et prefabs
- Créés par des scripts Editor réexécutables, menu `Tools/Harmont/`.
- Jamais de YAML (.unity, .prefab, .asset) édité à la main.
- Tout nouveau composant est ajouté au script de construction concerné, puis le menu est relancé.

## Méthode
- Lire seulement les fichiers cités par le ticket et leurs références directes.
- S'aider de `Docs/INDEX.md` (une ligne par fichier) et le tenir à jour à chaque ajout,
  suppression ou renommage.
- Rien hors ticket. Si un prérequis manque : le signaler et s'arrêter.
- Demander avant d'installer un outil ou un package.

## Fini =
- Le projet compile, console propre.
- Commit `Sxx-Tyy: résumé`.
- Réponse finale en 5 lignes maximum, sans recopier les fichiers.
