Imports System.Text.RegularExpressions

' Modulo applicativo specifico per la gestione dei browser web e la lettura dei titoli delle pagine.
Friend NotInheritable Class BrowserAppModule
    Inherits AppModuleLettore

    Private Shared ReadOnly _regexTitolo As New Regex("\s[-\u2013\u2014]\s(Google Chrome|Mozilla Firefox|Microsoft\W+Edge|Brave|Opera|Vivaldi|Chromium|Waterfox|LibreWolf).*$", RegexOptions.IgnoreCase Or RegexOptions.Compiled)

    ' WhatsApp Web in una scheda del browser: gli stessi comandi e la stessa lettura dei messaggi dell'app.
    Private ReadOnly _whatsApp As AiutoWhatsApp

    Public Sub New(lettore As WGLettoreSchermo, nomeApp As String)
        MyBase.New(lettore, nomeApp)
        _whatsApp = New AiutoWhatsApp(lettore)
    End Sub

    Public Overrides Function ComandoApp(codice As Integer, ctrl As Boolean, maiuscolo As Boolean) As String
        If Not AiutoWhatsApp.TitoloWhatsApp() Then Return ""
        Return _whatsApp.Comando(codice, ctrl, maiuscolo)
    End Function

    Public Overrides Sub EseguiComandoApp(id As String)
        _whatsApp.Esegui(id)
    End Sub

    Public Overrides Function DescrizioneComandoApp(id As String) As String
        Return AiutoWhatsApp.Descrizione(id)
    End Function

    Public Overrides Sub AllBattito()
        MyBase.AllBattito()
        If AiutoWhatsApp.TitoloWhatsApp() Then _whatsApp.Battito()
    End Sub

    Public Overrides Function AllFocus(elemento As UIAutomationClient.IUIAutomationElement, testoBase As String, ultimoElemento As UIAutomationClient.IUIAutomationElement) As String
        Try
            If AiutoWhatsApp.TitoloWhatsApp() AndAlso _whatsApp.EMessaggio(elemento) Then
                Dim testo As String = _whatsApp.TestoMessaggio(elemento)
                If testo <> "" Then Return testo
            End If
        Catch ex As Exception
            RegistroErrori.Scrivi("BrowserAppModule.AllFocus", ex)
        End Try
        Return testoBase
    End Function

    Public Overrides ReadOnly Property EApplicazioneBrowser As Boolean
        Get
            Return True
        End Get
    End Property

    Public Overrides Function TitoloPagina(titolo As String) As String
        Try
            Return _regexTitolo.Replace(If(titolo, ""), "").Trim()
        Catch exAtteso As Exception
            RegistroErrori.Scrivi("BrowserAppModule.TitoloPagina", exAtteso)
            Return If(titolo, "")
        End Try
    End Function

End Class
