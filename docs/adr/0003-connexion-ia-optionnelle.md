# ADR 0003 : connexion optionnelle à une IA (locale ou clé d’API)

- Statut : accepté.
- Date : 2026-12-15 (toutes les sources ci-dessous ont été consultées ce jour-là).

## Contexte

Il faut pouvoir connecter une IA locale ou distante pour affiner l’écran « Décrire », y compris via des abonnements « dans la mesure où l’éditeur et le vendeur l’autorisent ». FrameForge est local-first, sans télémétrie.

## Ce que disent les éditeurs

| Éditeur | Texte officiel | Décision |
| --- | --- | --- |
| Anthropic | « Anthropic does not permit third-party developers to offer Claude.ai login into their own applications, or to route requests through Free, Pro, Max, or Ultra plan credentials on behalf of their users. » Les développeurs « should use API key authentication through Claude Console ». Source : <https://code.claude.com/docs/en/legal-and-compliance> | Clé d’API uniquement. Abonnement refusé. Le pilotage de `claude -p` n’est pas implémenté : aucune autorisation explicite pour une application tierce, et les limites annoncées « assume ordinary, individual usage of Claude Code ». |
| OpenAI | « you can also choose to use your ChatGPT plan for AI requests in participating commercial apps and sites » ; « We’ve launched with a limited set of partners » ; programme réservé aux partenaires commerciaux. Source : <https://help.openai.com/en/articles/20001542-using-your-chatgpt-plan-in-other-apps-and-sites>. La documentation Codex recommande par ailleurs « API key authentication for programmatic Codex CLI workflows » (<https://developers.openai.com/codex/auth>). | Clé d’API uniquement. Aucun texte n’autorise une application tierce à piloter `codex exec` avec un forfait ChatGPT : non implémenté. |
| Google | Accéder aux services de Gemini CLI via un logiciel tiers (exemple « OpenClaw with Gemini CLI OAuth ») peut mener à la suspension ; les clés d’API Gemini Developer API sont une méthode prise en charge. Source : <https://github.com/google-gemini/gemini-cli/blob/main/docs/resources/tos-privacy.md> | Clé d’API Gemini (point de compatibilité OpenAI `https://generativelanguage.googleapis.com/v1beta/openai/`, <https://aistudio.google.com/docs/openai>). |
| Ollama | `http://localhost:11434/v1/`, `/v1/chat/completions` et `/v1/models` ; clé ignorée en local. <https://docs.ollama.com/api/openai-compatibility> | Fournisseur local. |
| LM Studio | `http://localhost:1234/v1`. <https://lmstudio.ai/docs/developer/openai-compat> | Fournisseur local. |
| llama.cpp | `llama-server` écoute par défaut sur `127.0.0.1:9931` d’après le README actuel (anciennement 8080 ; modifiable avec `--port`). <https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md> | Fournisseur local, port éditable. |
| Anthropic API | `POST https://api.anthropic.com/v1/messages`, en-têtes `x-api-key` et `anthropic-version`. <https://platform.claude.com/docs/en/api/messages> | Adaptateur Messages dédié. |

## Décision

1. Désactivé par défaut : aucune configuration, aucun appel réseau. `ai status` ne contacte rien.
2. Catalogue fermé et déclaratif (`catalog/ai-providers.json`, validé au chargement) : type de connexion, hôte HTTPS fixe pour les clés d’API, politique de l’éditeur, lien officiel, date de vérification. Les voies d’abonnement refusées y figurent avec leur raison et sont affichées dans l’interface.
3. Points de terminaison : fournisseurs distants épinglés à leur hôte HTTPS ; fournisseurs locaux limités à la boucle locale ; point personnalisé en boucle locale ou HTTPS explicite. Redirections désactivées, proxy ignoré, réponse bornée (256 Kio), délai de 120 s.
4. Aucune lecture, stockage ni réutilisation de jeton OAuth d’abonnement ; aucune automatisation de session web ; aucun lancement de CLI d’éditeur.
5. Clés dans `ISecretStore` (trousseau natif), jamais journalisées, affichées ni passées en argument ; test de connexion explicite.
6. Consentement distinct par fournisseur distant, aperçu exact du texte envoyé avant chaque envoi (CLI : `--confirm-send` ; bureau : bouton de confirmation), et journal local `ai-log.jsonl` (sans clé, borné).
7. L’IA ne produit que des suggestions JSON strictement validées (`AiSuggestionParser`) : propriétés inconnues rejetées, identifiants absents du catalogue écartés, réponse vide ou hors schéma rejetée. Le texte utilisateur est présenté au modèle comme non fiable ; aucune sortie ne déclenche d’action.
8. Architecture : `IAiProvider`, catalogue et validation dans `FrameForge.Core` (sans réseau) ; adaptateur HTTP, stockage et journal dans `FrameForge.Infrastructure`.

## Conséquences

- Les utilisateurs d’abonnements grand public ne peuvent pas les brancher ; ils disposent des clés d’API ou des modèles locaux. Si un éditeur ouvre explicitement cette voie, il suffira d’ajouter une entrée au catalogue après nouvelle vérification.
- Les modèles ne sont pas codés en dur : l’utilisateur saisit le nom exact.
- Les conditions des éditeurs évoluent : les dates de vérification sont affichées et doivent être revues.
