@{
    ExcludeRules = @(
        # Gli script si lanciano a mano e scrivono l'esito nella console.
        'PSAvoidUsingWriteHost',
        # New-BoxStl crea solo un file di prova in una cartella temporanea.
        'PSUseShouldProcessForStateChangingFunctions'
    )
}
