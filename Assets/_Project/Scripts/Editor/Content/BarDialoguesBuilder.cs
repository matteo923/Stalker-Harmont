using System.Collections.Generic;
using Harmont.Dialogue;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;

namespace Harmont.Editor
{
    /// <summary>
    /// Dialogues des habitués du bar, créés ou mis à jour par Build Hub (<see cref="QuestBuilderUtil.SaveDialogue"/> :
    /// le script fait foi).
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class BarDialoguesBuilder
    {
        public const string BarmanPath = QuestBuilderUtil.DialogueFolder + "/Dial_Barman.asset";
        public const string FencePath = QuestBuilderUtil.DialogueFolder + "/Dial_Fence.asset";
        public const string FenceInProgressPath = QuestBuilderUtil.DialogueFolder + "/Dial_Fence_InProgress.asset";
        public const string FenceReturnPath = QuestBuilderUtil.DialogueFolder + "/Dial_Fence_Return.asset";
        public const string FenceDonePath = QuestBuilderUtil.DialogueFolder + "/Dial_Fence_Done.asset";
        public const string TomasPath = QuestBuilderUtil.DialogueFolder + "/Dial_Tomas.asset";
        public const string TomasInProgressPath = QuestBuilderUtil.DialogueFolder + "/Dial_Tomas_InProgress.asset";
        public const string TomasReturnPath = QuestBuilderUtil.DialogueFolder + "/Dial_Tomas_Return.asset";
        public const string TomasGivenPath = QuestBuilderUtil.DialogueFolder + "/Dial_Tomas_Given.asset";
        public const string TomasThanksPath = QuestBuilderUtil.DialogueFolder + "/Dial_Tomas_Thanks.asset";

        public const string IrinaPath = QuestBuilderUtil.DialogueFolder + "/Dial_Irina.asset";
        public const string IrinaInProgressPath = QuestBuilderUtil.DialogueFolder + "/Dial_Irina_InProgress.asset";
        public const string IrinaFoundPath = QuestBuilderUtil.DialogueFolder + "/Dial_Irina_Found.asset";
        public const string IrinaReturnPath = QuestBuilderUtil.DialogueFolder + "/Dial_Irina_Return.asset";
        public const string IrinaSparedPath = QuestBuilderUtil.DialogueFolder + "/Dial_Irina_Spared.asset";
        public const string IrinaToldPath = QuestBuilderUtil.DialogueFolder + "/Dial_Irina_Told.asset";

        /// <summary>Issue de Q02 : trahison de Marek cachée à Irina, ou révélée contre ses économies.</summary>
        public const string BetrayalHiddenFlag = "q02_trahison_cachee";
        public const string BetrayalRevealedFlag = "q02_trahison_revelee";

        /// <summary>Issue de Q01 : boîte donnée à Tomas, ou vendue.</summary>
        public const string MedicineGivenFlag = "q01_boite_donnee";
        public const string MedicineSoldFlag = "q01_boite_vendue";
        /// <summary>Posé à la visite qui suit le don (<see cref="QuestAftermathNPC"/>) : le médicament a eu le temps d'agir.</summary>
        public const string DaughterBetterFlag = "q01_lena_mieux";

        /// <summary>Posé quand le Receleur a versé une avance : il ne doit plus que le reste.</summary>
        public const string AdvanceFlag = "main_act1_avance";
        const float AdvanceMoral = -3f;
        const string LogReport = "Campement vide. Voilà son carnet.";

        /// <summary>Accueil, nouvelles de la Zone et rumeur sur les Visiteurs ; chaque sujet ramène au comptoir.</summary>
        public static DialogueData SaveBarman() => QuestBuilderUtil.SaveDialogue(BarmanPath, dialogue =>
        {
            dialogue.speakerName = "Le Barman";
            dialogue.lines = new[]
            {
                QuestBuilderUtil.Line("accueil", "Porte fermée, arme rangée. Tu bois ou tu parles ?", BarmanTopics()),
                QuestBuilderUtil.Line("comptoir", "Quoi d'autre ?", BarmanTopics()),

                QuestBuilderUtil.Line("nouvelles", "Rien de bon. Les Vautours tiennent les ruelles, et le champ a encore bougé.",
                    QuestBuilderUtil.Choice("Les Vautours ?", "vautours"),
                    QuestBuilderUtil.Choice("Le champ ?", "champ"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),
                QuestBuilderUtil.Line("vautours", "Des Stalkers qui trouvent plus simple de fouiller les autres. Ils crient avant de tirer. Profites-en.",
                    QuestBuilderUtil.Choice("Et le champ ?", "champ"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),
                QuestBuilderUtil.Line("champ", "Des anomalies. Lance un boulon, regarde, marche ensuite. Les pressés y sont encore.",
                    QuestBuilderUtil.Choice("Et les Vautours ?", "vautours"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),

                QuestBuilderUtil.Line("visiteurs", "Des silhouettes de poussière. Elles restent au loin et te regardent. Au début.",
                    QuestBuilderUtil.Choice("Tu en as vu ?", "temoin"),
                    QuestBuilderUtil.Choice("Qu'est-ce qu'ils veulent ?", "rumeur"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),
                QuestBuilderUtil.Line("temoin", "Un seul. Une nuit, derrière la vitre. Il n'est pas entré. J'ai resservi tout le monde.",
                    QuestBuilderUtil.Choice("Qu'est-ce qu'il voulait ?", "rumeur"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),
                QuestBuilderUtil.Line("rumeur", "On dit qu'ils sentent ce que tu as fait. Aide un type, ils passent. Laisse-le crever, ils approchent.",
                    QuestBuilderUtil.Choice("Tu y crois ?", "avis"),
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir")),
                QuestBuilderUtil.Line("avis", "Je compte les verres. Les salauds reviennent moins souvent que les autres.",
                    QuestBuilderUtil.Choice("Autre chose.", "comptoir"),
                    QuestBuilderUtil.Choice("J'y penserai.", "depart")),

                QuestBuilderUtil.Line("depart", "C'est ça. Ferme bien derrière toi."),
            };
        });

        static DialogueChoice[] BarmanTopics() => new[]
        {
            QuestBuilderUtil.Choice("Quoi de neuf dans la Zone ?", "nouvelles"),
            QuestBuilderUtil.Choice("Et les Visiteurs ?", "visiteurs"),
            QuestBuilderUtil.Choice("Rien. Je repars.", "depart"),
        };

        /// <summary>
        /// Dialogues du Receleur selon l'état de <paramref name="contract"/>, la quête principale : offre, contrat en cours,
        /// retour, puis rien de neuf. Présentation et « Commercer » (sa boutique) restent offerts dans tous.
        /// Au retour, rendre le carnet termine la quête et pose <see cref="MainQuestBuilder.Act2Flag"/>.
        /// Null si le carnet manque ou si un dialogue est invalide (erreur déjà signalée).
        /// </summary>
        public static DialogueOption[] SaveFence(QuestData contract)
        {
            ItemData log = MainQuestBuilder.LoadLog();
            if (log == null) return null;
            DialogueData offer = SaveFenceDialogue(FencePath, "Doucement. On ne surprend pas un homme à sa table. Tu veux quoi ?",
                QuestBuilderUtil.Line("contrat", $"Kowalski. Parti camper à la décharge, jamais revenu. Retrouve-le. {MainQuestBuilder.Reward} au retour.",
                    QuestBuilderUtil.Choice("J'accepte.", "accord", QuestBuilderUtil.StartQuest(contract)),
                    QuestBuilderUtil.Choice("Je veux une avance.", "avance"),
                    QuestBuilderUtil.Choice("Pas maintenant.", "table")),
                QuestBuilderUtil.Line("avance", $"Un homme a disparu, et toi, tu comptes. {MainQuestBuilder.Advance} maintenant, le reste au retour. Je m'en souviendrai.",
                    QuestBuilderUtil.Choice($"Donne les {MainQuestBuilder.Advance}.", "accord_avance",
                        QuestBuilderUtil.Moral(AdvanceMoral, "Contract: bargained for an advance"),
                        QuestBuilderUtil.SetFlag(AdvanceFlag),
                        QuestBuilderUtil.GiveMoney(MainQuestBuilder.Advance),
                        QuestBuilderUtil.StartQuest(contract)),
                    QuestBuilderUtil.Choice("Garde ton argent. J'accepte.", "accord", QuestBuilderUtil.StartQuest(contract)),
                    QuestBuilderUtil.Choice("Laisse-moi réfléchir.", "table")),
                QuestBuilderUtil.Line("accord", "Bien. Cherche son campement. Il notait tout dans un carnet : rapporte-le-moi."),
                QuestBuilderUtil.Line("accord_avance", "Compte-les dehors. Cherche son campement et rapporte son carnet. Et ne disparais pas, toi aussi."));

            DialogueData inProgress = SaveFenceDialogue(FenceInProgressPath, "Déjà là ? Je ne te paie pas pour boire.",
                QuestBuilderUtil.Line("contrat", "Kowalski, à la décharge. Trouve son campement, rapporte son carnet. Ensuite, on parle d'argent.",
                    QuestBuilderUtil.Choice("Autre chose.", "table"),
                    QuestBuilderUtil.Choice("J'y vais.", "depart")));

            DialogueData back = SaveFenceDialogue(FenceReturnPath, "Tu as de la boue de la décharge sur les bottes. Alors ?",
                QuestBuilderUtil.Line("contrat", "Parle bas. Kowalski ?",
                    QuestBuilderUtil.Choice(LogReport, "paye", HandOver(MainQuestBuilder.FullPayEnding))
                        .When(QuestBuilderUtil.FlagIs(AdvanceFlag, false)),
                    QuestBuilderUtil.Choice(LogReport, "solde", HandOver(MainQuestBuilder.BalanceEnding))
                        .When(QuestBuilderUtil.FlagIs(AdvanceFlag, true)),
                    QuestBuilderUtil.Choice("Plus tard.", "table")),
                QuestBuilderUtil.Line("paye", $"Alors il a filé à la gare. L'imbécile. {MainQuestBuilder.Reward}, comme convenu. Garde ça pour toi."),
                QuestBuilderUtil.Line("solde",
                    $"Alors il a filé à la gare. L'imbécile. {MainQuestBuilder.Reward - MainQuestBuilder.Advance}, le reste de ton dû. Garde ça pour toi."));

            DialogueData done = SaveFenceDialogue(FenceDonePath, "Encore toi. Assieds-toi, ou achète.",
                QuestBuilderUtil.Line("contrat", "Rien pour toi aujourd'hui. Reste en vie, j'aurai bientôt du travail.",
                    QuestBuilderUtil.Choice("Autre chose.", "table"),
                    QuestBuilderUtil.Choice("Je repasserai.", "depart")));

            if (offer == null || inProgress == null || back == null || done == null) return null;
            return new[]
            {
                QuestBuilderUtil.Option(offer, 1, QuestBuilderUtil.QuestIs(contract, DialogueQuestState.NotStarted)),
                QuestBuilderUtil.Option(inProgress, 1, QuestBuilderUtil.QuestIs(contract, DialogueQuestState.InProgress)),
                QuestBuilderUtil.Option(back, 1, QuestBuilderUtil.QuestIs(contract, DialogueQuestState.AwaitingEnding)),
                QuestBuilderUtil.Option(done, 0), // sans condition : sa boutique reste toujours accessible
            };

            DialogueEffect[] HandOver(string ending) => new[]
            {
                QuestBuilderUtil.RemoveItem(log),
                QuestBuilderUtil.SetFlag(MainQuestBuilder.Act2Flag),
                QuestBuilderUtil.ResolveQuest(contract, ending),
            };
        }

        /// <summary>Accueil, présentation et sujets communs, plus les répliques de l'option « Contrat » (la première : « contrat »).</summary>
        static DialogueData SaveFenceDialogue(string path, string greeting, params DialogueLine[] contractLines) =>
            QuestBuilderUtil.SaveDialogue(path, dialogue =>
            {
                dialogue.speakerName = "Le Receleur";
                var lines = new List<DialogueLine>
                {
                    QuestBuilderUtil.Line("accueil", greeting, FenceTopics()),
                    QuestBuilderUtil.Line("table", "Autre chose ?", FenceTopics()),

                    QuestBuilderUtil.Line("presentation", "Celui qui achète ce que les autres n'osent pas garder. Pas de nom. Ici, on dit le Receleur.",
                        QuestBuilderUtil.Choice("D'où vient ta marchandise ?", "provenance"),
                        QuestBuilderUtil.Choice("Autre chose.", "table")),
                    QuestBuilderUtil.Line("provenance", "De gens qui n'en ont plus besoin. Ne pose pas la question deux fois.",
                        QuestBuilderUtil.Choice("Autre chose.", "table"),
                        QuestBuilderUtil.Choice("Compris. Je repars.", "depart")),
                };
                lines.AddRange(contractLines);
                lines.Add(QuestBuilderUtil.Line("depart", "Tu ne m'as pas vu."));
                dialogue.lines = lines.ToArray();
            });

        static DialogueChoice[] FenceTopics() => new[]
        {
            QuestBuilderUtil.Choice("Tu es qui ?", "presentation"),
            QuestBuilderUtil.Choice("Commercer", null, QuestBuilderUtil.OpenShop()),
            QuestBuilderUtil.Choice("Contrat", "contrat"),
            QuestBuilderUtil.Choice("Rien. Je repars.", "depart"),
        };

        /// <summary>
        /// Dialogues de Tomas selon l'état de <paramref name="milk"/> (Q01) : présentation et demande, recherche en cours, retour
        /// (donner la boîte, ou la lui vendre contre l'argent du lait), puis, après le don, remerciement et,
        /// à la visite suivante, nouvelles de Léna. Après la vente, il quitte le bar (<see cref="QuestAftermathNPC"/>).
        /// Null si le médicament manque ou si un dialogue est invalide (erreur déjà signalée).
        /// </summary>
        public static DialogueOption[] SaveTomas(QuestData milk)
        {
            ItemData medicine = PriceOfMilkBuilder.LoadMedicine();
            if (medicine == null) return null;

            DialogueData offer = SaveTomasDialogue(TomasPath,
                QuestBuilderUtil.Line("accueil", "Pardon. Je t'ai pris pour quelqu'un d'autre. Tu viens de dehors ?",
                    QuestBuilderUtil.Choice("Tu es qui ?", "presentation"),
                    QuestBuilderUtil.Choice("Tu attends quelqu'un ?", "espoir"),
                    QuestBuilderUtil.Choice("Laisse tomber.", "depart")),
                QuestBuilderUtil.Line("presentation", "Tomas. J'habite à deux rues. Je ne viens pas boire. C'est pour ma fille, Léna. Elle est malade.",
                    QuestBuilderUtil.Choice("Qu'est-ce qu'elle a ?", "maladie"),
                    QuestBuilderUtil.Choice("Je dois y aller.", "depart")),
                QuestBuilderUtil.Line("espoir", "N'importe qui d'assez bon pour écouter. Moi, c'est Tomas. Ma fille est malade. Léna.",
                    QuestBuilderUtil.Choice("Qu'est-ce qu'elle a ?", "maladie"),
                    QuestBuilderUtil.Choice("Je dois y aller.", "depart")),

                QuestBuilderUtil.Line("maladie", "Une fièvre qui ne tombe pas. Elle ne garde que le lait. Tout le reste, elle le rend.",
                    QuestBuilderUtil.Choice("Et les médicaments ?", "argent"),
                    QuestBuilderUtil.Choice("Qui veille sur elle ?", "voisine")),
                QuestBuilderUtil.Line("voisine", "La voisine, pour la nuit. Léna croit que je suis parti chercher du pain.",
                    QuestBuilderUtil.Choice("Et les médicaments ?", "argent"),
                    QuestBuilderUtil.Choice("Je dois y aller.", "depart")),
                QuestBuilderUtil.Line("argent", "J'ai vendu l'alliance, puis le poêle. Ce qui reste, c'est pour le lait. Je n'ai pas de quoi payer un médicament.",
                    QuestBuilderUtil.Choice("Je peux t'en chercher un.", "demande"),
                    QuestBuilderUtil.Choice("Rentre auprès d'elle.", "attente"),
                    QuestBuilderUtil.Choice("Je suis désolé.", "depart")),
                QuestBuilderUtil.Line("attente", "Les mains vides ? Non. J'attends. Quelqu'un finira bien par m'aider.",
                    QuestBuilderUtil.Choice("Tiens bon.", "depart")),

                QuestBuilderUtil.Line("demande", "Toi ? Une boîte suffirait. Des antibiotiques. Il doit bien en rester quelque part, dehors.",
                    QuestBuilderUtil.Choice("Je te la rapporte.", "accord", QuestBuilderUtil.StartQuest(milk)),
                    QuestBuilderUtil.Choice("Je ne promets rien.", "depart")),
                QuestBuilderUtil.Line("accord", "Une ambulance s'est renversée à la décharge. Personne n'ose approcher. Cherche là. Et reviens, surtout."),

                QuestBuilderUtil.Line("depart", "Je ne bouge pas d'ici. Si tu repasses, je serai là."));

            DialogueData inProgress = SaveTomasDialogue(TomasInProgressPath,
                QuestBuilderUtil.Line("accueil", "Tu l'as ? Non. Ça se voit à tes mains.",
                    QuestBuilderUtil.Choice("Comment va Léna ?", "nouvelles"),
                    QuestBuilderUtil.Choice("Je cherche encore.", "depart")),
                QuestBuilderUtil.Line("nouvelles", "Elle a bu un demi-verre de lait. Elle l'a gardé. C'était une bonne journée.",
                    QuestBuilderUtil.Choice("Je cherche encore.", "depart")),
                QuestBuilderUtil.Line("depart", "Une boîte. Une seule. Je t'attends ici."));

            DialogueData back = SaveTomasDialogue(TomasReturnPath,
                QuestBuilderUtil.Line("accueil", "Tu es revenu. Dis-moi que tu l'as.",
                    QuestBuilderUtil.Choice("Prends. C'est pour Léna.", "donne", HandOver(PriceOfMilkBuilder.GiveEnding, MedicineGivenFlag)),
                    QuestBuilderUtil.Choice($"Je l'ai. C'est {PriceOfMilkBuilder.Price}.", "prix"),
                    QuestBuilderUtil.Choice("Pas encore.", "depart")),
                QuestBuilderUtil.Line("prix", $"{PriceOfMilkBuilder.Price}. C'est tout ce que j'ai. C'est l'argent du lait. Elle ne garde rien d'autre.",
                    QuestBuilderUtil.Choice($"{PriceOfMilkBuilder.Price}, ou je la garde.", "vendu", HandOver(PriceOfMilkBuilder.SellEnding, MedicineSoldFlag)),
                    QuestBuilderUtil.Choice("Garde ton argent. Prends-la.", "donne", HandOver(PriceOfMilkBuilder.GiveEnding, MedicineGivenFlag))),
                QuestBuilderUtil.Line("donne", "Rien ? Tu ne veux rien ? Alors ce soir elle aura le médicament, et le lait. Je lui dirai ton visage."),
                QuestBuilderUtil.Line("vendu", "Tiens. Compte, si tu veux. Le médicament ce soir. Pour le lait, je trouverai. Je vendrai autre chose."),
                QuestBuilderUtil.Line("depart", "Je t'en prie. Ne tarde pas."));

            DialogueData given = SaveTomasDialogue(TomasGivenPath,
                QuestBuilderUtil.Line("accueil", "La fièvre est tombée. Léna a réclamé du pain. Du pain, tu te rends compte ?",
                    QuestBuilderUtil.Choice("Qu'est-ce que tu fais encore ici ?", "merci"),
                    QuestBuilderUtil.Choice("Prends soin d'elle.", null)),
                QuestBuilderUtil.Line("merci", "Je t'attendais, pour te le dire. Maintenant, je peux rentrer."));

            DialogueData thanks = SaveTomasDialogue(TomasThanksPath,
                QuestBuilderUtil.Line("accueil", "Je finis mon verre d'eau, mes jambes tremblent. Repasse. Je te dirai comment elle va."));

            if (offer == null || inProgress == null || back == null || thanks == null || given == null) return null;
            return new[]
            {
                QuestBuilderUtil.Option(offer, 0, QuestBuilderUtil.QuestIs(milk, DialogueQuestState.NotStarted)),
                QuestBuilderUtil.Option(inProgress, 0, QuestBuilderUtil.QuestIs(milk, DialogueQuestState.InProgress)),
                QuestBuilderUtil.Option(back, 0, QuestBuilderUtil.QuestIs(milk, DialogueQuestState.AwaitingEnding)),
                QuestBuilderUtil.Option(thanks, 0, QuestBuilderUtil.FlagIs(MedicineGivenFlag, true)),
                QuestBuilderUtil.Option(given, 1, QuestBuilderUtil.FlagIs(DaughterBetterFlag, true)),
            };

            DialogueEffect[] HandOver(string ending, string flag) => new[]
            {
                QuestBuilderUtil.RemoveItem(medicine),
                QuestBuilderUtil.SetFlag(flag),
                QuestBuilderUtil.ResolveQuest(milk, ending),
            };
        }

        static DialogueData SaveTomasDialogue(string path, params DialogueLine[] lines) =>
            QuestBuilderUtil.SaveDialogue(path, dialogue =>
            {
                dialogue.speakerName = "Tomas";
                dialogue.lines = lines;
            });

        /// <summary>
        /// Dialogues d'Irina selon l'état de <paramref name="frequency"/> (Q02) : présentation et demande, recherche en cours, PDA trouvé, retour
        /// (lui cacher la trahison de son frère, ou la révéler contre ses économies), puis une suite par issue.
        /// Null si le PDA manque ou si un dialogue est invalide (erreur déjà signalée).
        /// </summary>
        public static DialogueOption[] SaveIrina(QuestData frequency)
        {
            ItemData pda = LastFrequencyBuilder.LoadPda();
            if (pda == null) return null;

            DialogueData offer = SaveIrinaDialogue(IrinaPath,
                QuestBuilderUtil.Line("accueil", "Chut. Écoute la radio. Là, sous le souffle. Tu n'entends pas une voix ?",
                    QuestBuilderUtil.Choice("Quelle voix ?", "frere"),
                    QuestBuilderUtil.Choice("Tu es qui ?", "presentation"),
                    QuestBuilderUtil.Choice("Je n'entends rien.", "depart")),
                QuestBuilderUtil.Line("presentation", "Irina. Mon frère, c'est Marek. Il tenait la radio, pour son équipe.",
                    QuestBuilderUtil.Choice("Où est-il ?", "frere"),
                    QuestBuilderUtil.Choice("Je dois y aller.", "depart")),
                QuestBuilderUtil.Line("frere", "Marek. Il m'appelait chaque soir, sur la même fréquence. Son équipe est partie. Depuis, plus rien.",
                    QuestBuilderUtil.Choice("Quelqu'un les a cherchés ?", "demande"),
                    QuestBuilderUtil.Choice("Je suis désolé.", "depart")),
                QuestBuilderUtil.Line("demande", "Personne. Il gardait tout dans son PDA. Mon prénom est gravé au dos. Si tu le trouves, je saurai.",
                    QuestBuilderUtil.Choice("Je le chercherai.", "accord", QuestBuilderUtil.StartQuest(frequency)),
                    QuestBuilderUtil.Choice("Je ne promets rien.", "depart")),
                QuestBuilderUtil.Line("accord", "Merci. Même si c'est la fin que je crois. Je préfère savoir."),
                QuestBuilderUtil.Line("depart", "Je reste ici. La radio capte mieux, près du comptoir."));

            DialogueData inProgress = SaveIrinaDialogue(IrinaInProgressPath,
                QuestBuilderUtil.Line("accueil", "Toujours rien sur sa fréquence. Et toi ?",
                    QuestBuilderUtil.Choice("Comment était-il ?", "souvenir"),
                    QuestBuilderUtil.Choice("Je cherche encore.", "depart")),
                QuestBuilderUtil.Line("souvenir", "Il devait de l'argent à tout le monde. Et il partageait tout ce qu'il avait. C'était Marek.",
                    QuestBuilderUtil.Choice("Je cherche encore.", "depart")),
                QuestBuilderUtil.Line("depart", "Son PDA. Mon prénom au dos. Tu ne peux pas te tromper."));

            // PDA en poche, signal pas encore trouvé : Irina peut n'avoir jamais été rencontrée, elle se présente.
            DialogueData found = SaveIrinaDialogue(IrinaFoundPath,
                QuestBuilderUtil.Line("accueil", "Ce PDA. Mon prénom est gravé au dos. Irina. C'est celui de Marek, mon frère. Tu l'as eu où ?",
                    QuestBuilderUtil.Choice("Au pied d'un grillage, à la décharge.", "signal"),
                    QuestBuilderUtil.Choice("Plus tard.", "depart")),
                QuestBuilderUtil.Line("signal", "Il ne le lâchait jamais. Son dernier signal venait de là-bas, sous un transformateur. Va voir. S'il te plaît.",
                    QuestBuilderUtil.Choice("J'y vais.", "depart")),
                QuestBuilderUtil.Line("depart", "Je reste à l'écoute. Reviens me dire."));

            DialogueData back = SaveIrinaDialogue(IrinaReturnPath,
                QuestBuilderUtil.Line("accueil", "C'est le sien. Je reconnais la gravure. Il est mort, c'est ça ? Qu'est-ce qu'il y a dedans ?",
                    QuestBuilderUtil.Choice("Plus rien. Il est mort à son poste.", "cache", HandOver(LastFrequencyBuilder.HideEnding, BetrayalHiddenFlag)),
                    QuestBuilderUtil.Choice($"La vérité. Elle coûte {LastFrequencyBuilder.Price}.", "prix"),
                    QuestBuilderUtil.Choice("Laisse-moi encore un peu de temps.", "depart")),
                QuestBuilderUtil.Line("prix", $"{LastFrequencyBuilder.Price}... Ce sont mes économies. C'était pour partir d'ici, avec lui.",
                    QuestBuilderUtil.Choice($"{LastFrequencyBuilder.Price}, et tu sauras tout.", "revele", HandOver(LastFrequencyBuilder.RevealEnding, BetrayalRevealedFlag)),
                    QuestBuilderUtil.Choice("Garde-les. Il est mort à son poste.", "cache", HandOver(LastFrequencyBuilder.HideEnding, BetrayalHiddenFlag))),
                QuestBuilderUtil.Line("cache", "À son poste. Oui. C'est bien lui. Il n'aurait jamais laissé les autres. Merci."),
                QuestBuilderUtil.Line("revele", "Sa voix... Il les a vendus. Toute l'équipe. Et moi, je paie pour l'entendre. Va-t'en."),
                QuestBuilderUtil.Line("depart", "Tu l'as écouté. Je le vois à ta tête. Ne me fais pas attendre."));

            DialogueData spared = SaveIrinaDialogue(IrinaSparedPath,
                QuestBuilderUtil.Line("accueil", "J'ai raconté à la salle comment il est mort. Ils ont levé leur verre. Même le Receleur."));
            DialogueData told = SaveIrinaDialogue(IrinaToldPath,
                QuestBuilderUtil.Line("accueil", "J'ai changé de fréquence. Laisse-moi."));

            if (offer == null || inProgress == null || found == null || back == null || spared == null || told == null) return null;
            return new[]
            {
                QuestBuilderUtil.Option(offer, 0, QuestBuilderUtil.QuestIs(frequency, DialogueQuestState.NotStarted)),
                QuestBuilderUtil.Option(found, 1, QuestBuilderUtil.QuestIs(frequency, DialogueQuestState.InProgress), QuestBuilderUtil.HasItem(pda)),
                QuestBuilderUtil.Option(inProgress, 0, QuestBuilderUtil.QuestIs(frequency, DialogueQuestState.InProgress)),
                QuestBuilderUtil.Option(back, 0, QuestBuilderUtil.QuestIs(frequency, DialogueQuestState.AwaitingEnding)),
                QuestBuilderUtil.Option(spared, 0, QuestBuilderUtil.FlagIs(BetrayalHiddenFlag, true)),
                QuestBuilderUtil.Option(told, 0, QuestBuilderUtil.FlagIs(BetrayalRevealedFlag, true)),
            };

            DialogueEffect[] HandOver(string ending, string flag) => new[]
            {
                QuestBuilderUtil.RemoveItem(pda),
                QuestBuilderUtil.SetFlag(flag),
                QuestBuilderUtil.ResolveQuest(frequency, ending),
            };
        }

        static DialogueData SaveIrinaDialogue(string path, params DialogueLine[] lines) =>
            QuestBuilderUtil.SaveDialogue(path, dialogue =>
            {
                dialogue.speakerName = "Irina";
                dialogue.lines = lines;
            });

        /// <summary>Dialogues d'un client selon la morale du joueur (<see cref="BarPatronNPC"/>).</summary>
        public readonly struct PatronDialogues
        {
            public readonly DialogueData high, medium, low;

            public PatronDialogues(DialogueData high, DialogueData medium, DialogueData low)
            {
                this.high = high;
                this.medium = medium;
                this.low = low;
            }

            public bool IsComplete => high != null && medium != null && low != null;
        }

        /// <summary>
        /// Les trois clients (SK_Civil_Client1 à 3). Morale haute : rumeurs utiles, vraies en jeu ; moyenne : banalités ;
        /// basse : méfiance, ou silence hostile (l'ouvrier).
        /// </summary>
        public static PatronDialogues[] SaveClients() => new[] { SaveClient1(), SaveClient2(), SaveClient3() };

        /// <summary>Vieux barbu à chapka : les Visiteurs.</summary>
        static PatronDialogues SaveClient1() => SavePatron("Client1", "Vieil habitué",
            new[]
            {
                QuestBuilderUtil.Line("accueil", "Assieds-toi. On m'a parlé de toi, en bien. C'est rare. Tu veux un conseil de vieux ?",
                    QuestBuilderUtil.Choice("Sur les Visiteurs ?", "silence"),
                    QuestBuilderUtil.Choice("Comment les repousser ?", "eclat"),
                    QuestBuilderUtil.Choice("Une autre fois.", "depart")),
                QuestBuilderUtil.Line("silence", "Écoute la rue. Quand les bruits s'éteignent sans raison, il y en a un tout près. Ne cours pas vers le silence.",
                    QuestBuilderUtil.Choice("Et s'il approche ?", "eclat"),
                    QuestBuilderUtil.Choice("Merci, l'ancien.", "depart")),
                QuestBuilderUtil.Line("eclat", "Un Éclat. Ça se ramasse près des cheveux d'ange. Trois fois, il les repousse. Compte bien.",
                    QuestBuilderUtil.Choice("À quoi je les reconnais ?", "silence"),
                    QuestBuilderUtil.Choice("Merci, l'ancien.", "depart")),
                QuestBuilderUtil.Line("depart", "Reviens entier. J'aime bien les visages connus."),
            },
            new[]
            {
                QuestBuilderUtil.Line("accueil", "Il fait froid. Il faisait déjà froid hier.",
                    QuestBuilderUtil.Choice("Et demain ?", "demain"),
                    QuestBuilderUtil.Choice("Bonne soirée.", null)),
                QuestBuilderUtil.Line("demain", "Froid. On s'y fait. On se fait à tout."),
            },
            new[]
            {
                QuestBuilderUtil.Line("accueil", "Je sais ce qu'on raconte sur toi. Cette chaise est prise.",
                    QuestBuilderUtil.Choice("Il n'y a personne.", "personne"),
                    QuestBuilderUtil.Choice("Je m'en vais.", null)),
                QuestBuilderUtil.Line("personne", "Elle est prise quand même."),
            });

        /// <summary>Ouvrier au casque jaune : les anomalies.</summary>
        static PatronDialogues SaveClient2() => SavePatron("Client2", "Ouvrier au casque",
            new[]
            {
                QuestBuilderUtil.Line("accueil", "Hé, c'est toi qui aides les gens, dehors ? Alors écoute, ça peut te servir.",
                    QuestBuilderUtil.Choice("Le champ ?", "gravier"),
                    QuestBuilderUtil.Choice("La gelée ?", "gelee"),
                    QuestBuilderUtil.Choice("Pas maintenant.", "depart")),
                QuestBuilderUtil.Line("gravier", "Regarde le sol. Du gravier aplati en rond, bien net : n'y mets pas le pied. Ça t'écrase en un rien de temps.",
                    QuestBuilderUtil.Choice("Et la gelée ?", "gelee"),
                    QuestBuilderUtil.Choice("Et les artefacts ?", "artefacts"),
                    QuestBuilderUtil.Choice("Je retiens.", "depart")),
                QuestBuilderUtil.Line("gelee", "Elle brûle encore quand tu en es sorti. Garde un bandage à portée : ça arrête tout de suite.",
                    QuestBuilderUtil.Choice("Et le champ ?", "gravier"),
                    QuestBuilderUtil.Choice("Et les artefacts ?", "artefacts"),
                    QuestBuilderUtil.Choice("Je retiens.", "depart")),
                QuestBuilderUtil.Line("artefacts", "Au bord des anomalies, jamais au milieu. Si tu dois entrer pour l'attraper, tu t'y prends mal.",
                    QuestBuilderUtil.Choice("Je retiens.", "depart")),
                QuestBuilderUtil.Line("depart", "Fais attention à toi. Des comme toi, on n'en a pas de rechange."),
            },
            new[]
            {
                QuestBuilderUtil.Line("accueil", "Dix heures debout, et le casque me gratte. Tu bois quelque chose ?",
                    QuestBuilderUtil.Choice("Tu travailles où ?", "travail"),
                    QuestBuilderUtil.Choice("Non, merci.", null)),
                QuestBuilderUtil.Line("travail", "Là où ça s'écroule. Il y a de quoi faire."),
            },
            new[] { QuestBuilderUtil.Line("accueil", "...") });

        /// <summary>Femme à l'écharpe turquoise : les Vautours et les blessés.</summary>
        static PatronDialogues SaveClient3() => SavePatron("Client3", "Femme à l'écharpe",
            new[]
            {
                QuestBuilderUtil.Line("accueil", "Tu as une tête honnête. Je sors souvent, tu sais. Je vois des choses.",
                    QuestBuilderUtil.Choice("Les Vautours ?", "vautours"),
                    QuestBuilderUtil.Choice("Des blessés ?", "blesses"),
                    QuestBuilderUtil.Choice("Je te laisse.", "depart")),
                QuestBuilderUtil.Line("vautours", "Éteins ta lampe avant les ruelles. Allumée, ils te repèrent aussitôt. Dans le noir, tu as le temps de passer.",
                    QuestBuilderUtil.Choice("Et les blessés ?", "blesses"),
                    QuestBuilderUtil.Choice("C'est noté.", "depart")),
                QuestBuilderUtil.Line("blesses", "Il y en a qui demandent de l'aide. Une conserve ou une trousse leur suffit. Ils n'oublient pas de remercier.",
                    QuestBuilderUtil.Choice("Et les Vautours ?", "vautours"),
                    QuestBuilderUtil.Choice("C'est noté.", "depart")),
                QuestBuilderUtil.Line("depart", "Va. Et si on te demande, je ne t'ai rien dit."),
            },
            new[]
            {
                QuestBuilderUtil.Line("accueil", "Jolie écharpe, hein ? Elle vient d'avant.",
                    QuestBuilderUtil.Choice("Avant quoi ?", "avant"),
                    QuestBuilderUtil.Choice("Très jolie.", null)),
                QuestBuilderUtil.Line("avant", "Avant. Tout le monde ici dit « avant ». Personne ne finit la phrase."),
            },
            new[]
            {
                QuestBuilderUtil.Line("accueil", "Garde tes mains où je peux les voir.",
                    QuestBuilderUtil.Choice("Je veux juste parler.", "parler"),
                    QuestBuilderUtil.Choice("Je m'en vais.", null)),
                QuestBuilderUtil.Line("parler", "Les autres aussi voulaient parler. Recule."),
            });

        static PatronDialogues SavePatron(string id, string speakerName, DialogueLine[] high, DialogueLine[] medium, DialogueLine[] low)
        {
            DialogueData Save(string moral, DialogueLine[] lines) =>
                QuestBuilderUtil.SaveDialogue($"{QuestBuilderUtil.DialogueFolder}/Dial_{id}_{moral}.asset", dialogue =>
                {
                    dialogue.speakerName = speakerName;
                    dialogue.lines = lines;
                });
            return new PatronDialogues(Save("High", high), Save("Medium", medium), Save("Low", low));
        }
    }
}
