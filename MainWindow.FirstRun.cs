namespace Rempart;

// Questions posées une seule fois, au premier lancement après l'installation :
// retenir les mots de passe, puis reprendre les onglets de Chrome et Firefox.
public partial class MainWindow
{
    async Task RunStartupQuestionsAsync()
    {
        AskRememberPasswordsOnce();
        await OfferTabImportAtStartupAsync();
    }

    /// <summary>
    /// Demande, une seule fois, s'il faut retenir les mots de passe. Rien n'est enregistré sans un « Oui ».
    /// Si l'option est déjà activée (réglée avant cette version), la question n'est pas posée.
    /// </summary>
    void AskRememberPasswordsOnce()
    {
        if (_settings.PasswordQuestionAsked) return;
        _settings.PasswordQuestionAsked = true;
        if (_settings.RememberPasswords) { _settings.Save(); return; }

        var dialog = new QuestionWindow(
            "Mots de passe",
            "Voulez-vous que Rempart retienne vos mots de passe ?",
            new[]
            {
                "Quand vous vous connectez à un site, Rempart propose d'enregistrer le mot de passe.",
                "À la visite suivante, l'identifiant et le mot de passe sont remplis tout seuls.",
                "Ils sont chiffrés sur ce PC, liés à votre session Windows, et jamais enregistrés dans un onglet privé.",
            },
            "Vous pourrez changer d'avis à tout moment dans Paramètres → Données.",
            yes: "Oui, les retenir",
            no: "Non merci") { Owner = this };

        if (dialog.ShowDialog() == true)
        {
            _settings.RememberPasswords = true;
            foreach (var t in _tabs) if (t.Core is not null) ApplyPasswordSettings(t);
        }
        _settings.Save();
    }
}
