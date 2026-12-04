Imports System.Text
Imports System.Text.RegularExpressions
Imports UIAutomationClient

' ============================================================================================
' WhatsApp: l'app per Windows (che dentro è la pagina web di WhatsApp) e WhatsApp Web nel browser.
' - I messaggi si leggono puliti: chi scrive, il testo, l'ora e, per quelli mandati, lo stato (inviato, consegnato, letto), senza i nomi
'   delle icone.
' - I messaggi che arrivano nella chat aperta si leggono da soli (si attiva e disattiva con Insert+Maiuscolo+N).
' - Comandi, con il tasto dei comandi del lettore:
'     Insert+N            l'ultimo messaggio; premuto di nuovo entro 4 secondi, quello prima, e così via
'     Insert+Maiuscolo+N  attiva o disattiva la lettura automatica dei messaggi in arrivo
'     Insert+E            porta il cursore nella casella per scrivere
'     Insert+U            porta il fuoco sull'ultimo messaggio, per scorrere i messaggi con le frecce
'     Insert+I            il nome della chat aperta
' La pagina di WhatsApp cambia spesso: tutto si cerca per ruolo (row, application, textbox) e mai per classe o posizione fissa.
' ============================================================================================
Friend NotInheritable Class AiutoWhatsApp

    Private Const RuoloAria As Integer = DescrittoreElementi.ProprietaRuoloAria
    Private Const ChiaveImpostazione As String = "whatsapp_messaggi_automatici"
    Private Const VK_N As Integer = &H4E
    Private Const VK_E As Integer = &H45
    Private Const VK_U As Integer = &H55
    Private Const VK_I As Integer = &H49

    Private Shared ReadOnly NomeIcona As New Regex("^[a-z0-9]+(-[a-z0-9]+)+$", RegexOptions.Compiled)
    Private Shared ReadOnly FormatoOra As New Regex("^\d{1,2}[:.]\d{2}(\s?(AM|PM))?$", RegexOptions.Compiled Or RegexOptions.IgnoreCase)
    Private Shared ReadOnly Stati As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {"letto", "letto"}, {"read", "letto"}, {"consegnato", "consegnato"}, {"delivered", "consegnato"},
        {"inviato", "inviato"}, {"sent", "inviato"}, {"in attesa", "in attesa"}, {"pending", "in attesa"}}
    Private Shared ReadOnly PrefissiScrittura As String() = {"scrivi a ", "type to ", "messaggio a ", "message "}

    Private ReadOnly _lettore As WGLettoreSchermo
    Private _contenitore As IUIAutomationElement
    Private _contenitoreTick As Integer
    Private _ultimaChiave As String = ""
    Private _battitoTick As Integer
    Private _indiceLettura As Integer
    Private _letturaTick As Integer

    Public Sub New(lettore As WGLettoreSchermo)
        _lettore = lettore
    End Sub

    ''' <summary>Vero se in primo piano c'è WhatsApp: l'app, oppure una scheda del browser con WhatsApp Web.</summary>
    Public Shared Function TitoloWhatsApp() As Boolean
        Try
            Dim finestra As IntPtr = NativoLettore.GetForegroundWindow()
            If finestra = IntPtr.Zero Then Return False
            Dim lunghezza As Integer = NativoLettore.GetWindowTextLength(finestra)
            If lunghezza <= 0 OrElse lunghezza > 500 Then Return False
            Dim testo As New StringBuilder(lunghezza + 1)
            NativoLettore.GetWindowText(finestra, testo, testo.Capacity)
            Return testo.ToString().IndexOf("WhatsApp", StringComparison.OrdinalIgnoreCase) >= 0
        Catch ex As Exception
            RegistroErrori.Scrivi("AiutoWhatsApp.TitoloWhatsApp", ex)
            Return False
        End Try
    End Function

    Private ReadOnly Property Descrittore As DescrittoreElementi
        Get
            Return _lettore.DescrittoreApp
        End Get
    End Property

    ' ---------------------------------------------------------------- comandi

    Public Function Comando(codice As Integer, ctrl As Boolean, maiuscolo As Boolean) As String
        If ctrl Then Return ""
        Select Case codice
            Case VK_N
                Return If(maiuscolo, "automatici", "ultimo")
            Case VK_E
                If Not maiuscolo Then Return "scrivi"
            Case VK_U
                If Not maiuscolo Then Return "vaiultimo"
            Case VK_I
                If Not maiuscolo Then Return "chat"
        End Select
        Return ""
    End Function

    Public Shared Function Descrizione(id As String) As String
        Select Case id
            Case "ultimo" : Return "legge l'ultimo messaggio; premuto di nuovo, quelli prima"
            Case "automatici" : Return "attiva o disattiva la lettura automatica dei messaggi in arrivo"
            Case "scrivi" : Return "porta il cursore nella casella per scrivere"
            Case "vaiultimo" : Return "porta il fuoco sull'ultimo messaggio"
            Case "chat" : Return "dice il nome della chat aperta"
        End Select
        Return ""
    End Function

    Public Sub Esegui(id As String)
        Try
            Select Case id
                Case "ultimo"
                    LeggiMessaggioIndietro()
                Case "automatici"
                    Dim attivi As Boolean = Not LetturaAutomatica()
                    ConfigLettore.Scrivi(ChiaveImpostazione, If(attivi, "true", "false"))
                    _lettore.ParlaApp(If(attivi, "lettura automatica dei messaggi in arrivo attivata", "lettura automatica dei messaggi in arrivo disattivata"), True)
                Case "scrivi"
                    Dim casella As IUIAutomationElement = CasellaScrittura()
                    If casella Is Nothing Then
                        _lettore.ParlaApp("nessuna casella per scrivere: apri prima una chat", True)
                    Else
                        casella.SetFocus()
                    End If
                Case "vaiultimo"
                    Dim messaggi As List(Of IUIAutomationElement) = ElencoMessaggi()
                    If messaggi.Count = 0 Then
                        _lettore.ParlaApp("nessun messaggio: apri prima una chat", True)
                    Else
                        messaggi(messaggi.Count - 1).SetFocus()
                    End If
                Case "chat"
                    Dim nome As String = NomeChat()
                    _lettore.ParlaApp(If(nome = "", "non riesco a leggere il nome della chat", nome), True)
            End Select
        Catch ex As Exception
            RegistroErrori.Scrivi("AiutoWhatsApp.Esegui " & id, ex)
        End Try
    End Sub

    Private Sub LeggiMessaggioIndietro()
        Dim adesso As Integer = Environment.TickCount
        If adesso - _letturaTick < 4000 Then _indiceLettura += 1 Else _indiceLettura = 0
        _letturaTick = adesso
        Dim messaggi As List(Of IUIAutomationElement) = ElencoMessaggi()
        If messaggi.Count = 0 Then
            _lettore.ParlaApp("nessun messaggio: apri prima una chat", True)
            Return
        End If
        If _indiceLettura >= messaggi.Count Then
            _indiceLettura = messaggi.Count - 1
            _lettore.ParlaApp("inizio dei messaggi caricati. " & TestoMessaggio(messaggi(0)), True)
            Return
        End If
        Dim testo As String = TestoMessaggio(messaggi(messaggi.Count - 1 - _indiceLettura))
        _lettore.ParlaApp(If(testo = "", "messaggio vuoto", testo), True)
    End Sub

    ' ---------------------------------------------------------------- lettura automatica

    Private Shared Function LetturaAutomatica() As Boolean
        Return Not String.Equals(ConfigLettore.Leggi(ChiaveImpostazione, "true").Trim(), "false", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Ogni 800 millisecondi guarda l'ultimo messaggio della chat aperta: se è nuovo e arriva da un altro, lo dice.</summary>
    Public Sub Battito()
        Try
            Dim adesso As Integer = Environment.TickCount
            If adesso - _battitoTick < 800 Then Return
            _battitoTick = adesso
            If Not LetturaAutomatica() Then Return
            If _contenitore Is Nothing OrElse adesso - _contenitoreTick > 3000 Then
                _contenitoreTick = adesso
                Dim messaggi As List(Of IUIAutomationElement) = ElencoMessaggi()
                Dim nuovo As IUIAutomationElement = Nothing
                If messaggi.Count > 0 Then nuovo = _lettore.WalkerControlloApp.GetParentElement(messaggi(messaggi.Count - 1))
                If nuovo Is Nothing Then
                    _contenitore = Nothing
                    _ultimaChiave = ""
                    Return
                End If
                If _contenitore Is Nothing OrElse Not _lettore.StessoElementoApp(_contenitore, nuovo) Then
                    ' chat cambiata: si prende nota dell'ultimo messaggio senza dirlo
                    _contenitore = nuovo
                    _ultimaChiave = _lettore.ChiaveElementoApp(messaggi(messaggi.Count - 1))
                    Return
                End If
            End If
            Dim ultimo As IUIAutomationElement = _lettore.WalkerControlloApp.GetLastChildElement(_contenitore)
            If ultimo Is Nothing Then Return
            Dim chiave As String = _lettore.ChiaveElementoApp(ultimo)
            If chiave = "" OrElse chiave = _ultimaChiave Then Return
            Dim primaVolta As Boolean = _ultimaChiave = ""
            _ultimaChiave = chiave
            If primaVolta Then Return
            Dim uscente As Boolean = False
            Dim testo As String = TestoMessaggio(ultimo, uscente)
            If testo <> "" AndAlso Not uscente Then _lettore.ParlaApp(testo, False)
        Catch ex As Exception
            _contenitore = Nothing
            _lettore.ScriviLogApp("AiutoWhatsApp.Battito: " & ex.Message)
        End Try
    End Sub

    ' ---------------------------------------------------------------- elementi della pagina

    Private Function Radice() As IUIAutomationElement
        Try
            Dim finestra As IntPtr = NativoLettore.GetForegroundWindow()
            If finestra = IntPtr.Zero OrElse _lettore.AutomazioneApp Is Nothing Then Return Nothing
            Return _lettore.AutomazioneApp.ElementFromHandle(finestra)
        Catch ex As Exception
            _lettore.ScriviLogApp("AiutoWhatsApp.Radice: " & ex.Message)
            Return Nothing
        End Try
    End Function

    Private Function ConRuolo(ruolo As String) As IUIAutomationCondition
        Return _lettore.AutomazioneApp.CreatePropertyCondition(RuoloAria, ruolo)
    End Function

    ''' <summary>Il riquadro della chat aperta: in WhatsApp ha il ruolo application.</summary>
    Private Function PannelloChat() As IUIAutomationElement
        Try
            Dim r As IUIAutomationElement = Radice()
            If r Is Nothing Then Return Nothing
            Return r.FindFirst(TreeScope.TreeScope_Descendants, ConRuolo("application"))
        Catch ex As Exception
            _lettore.ScriviLogApp("AiutoWhatsApp.PannelloChat: " & ex.Message)
            Return Nothing
        End Try
    End Function

    ''' <summary>I messaggi caricati della chat aperta, dal più vecchio al più nuovo.</summary>
    Public Function ElencoMessaggi() As List(Of IUIAutomationElement)
        Dim elenco As New List(Of IUIAutomationElement)()
        Try
            Dim pannello As IUIAutomationElement = PannelloChat()
            If pannello Is Nothing Then Return elenco
            Dim righe As IUIAutomationElementArray = pannello.FindAll(TreeScope.TreeScope_Descendants, ConRuolo("row"))
            If righe Is Nothing Then Return elenco
            For i As Integer = 0 To righe.Length - 1
                elenco.Add(righe.GetElement(i))
            Next
        Catch ex As Exception
            _lettore.ScriviLogApp("AiutoWhatsApp.Messaggi: " & ex.Message)
        End Try
        Return elenco
    End Function

    Private Function CasellaScrittura() As IUIAutomationElement
        Try
            Dim r As IUIAutomationElement = Radice()
            If r Is Nothing Then Return Nothing
            Dim caselle As IUIAutomationElementArray = r.FindAll(TreeScope.TreeScope_Descendants, ConRuolo("textbox"))
            If caselle Is Nothing OrElse caselle.Length = 0 Then Return Nothing
            ' La casella dei messaggi è l'ultima della pagina (la prima è quella di ricerca delle chat), nel riquadro in basso.
            Return caselle.GetElement(caselle.Length - 1)
        Catch ex As Exception
            _lettore.ScriviLogApp("AiutoWhatsApp.CasellaScrittura: " & ex.Message)
            Return Nothing
        End Try
    End Function

    Private Function NomeChat() As String
        Try
            Dim casella As IUIAutomationElement = CasellaScrittura()
            If casella Is Nothing Then Return ""
            Dim nome As String = Descrittore.Nome(casella).Trim()
            For Each prefisso As String In PrefissiScrittura
                If nome.StartsWith(prefisso, StringComparison.OrdinalIgnoreCase) AndAlso nome.Length > prefisso.Length Then Return "chat con " & nome.Substring(prefisso.Length).Trim()
            Next
        Catch ex As Exception
            _lettore.ScriviLogApp("AiutoWhatsApp.NomeChat: " & ex.Message)
        End Try
        Return ""
    End Function

    ''' <summary>Vero se l'elemento è un messaggio della chat aperta (una riga dentro il riquadro della chat).</summary>
    Public Function EMessaggio(elemento As IUIAutomationElement) As Boolean
        Try
            If elemento Is Nothing OrElse Descrittore.RuoloAria(elemento) <> "row" Then Return False
            Dim corrente As IUIAutomationElement = _lettore.WalkerControlloApp.GetParentElement(elemento)
            For salto As Integer = 1 To 8
                If corrente Is Nothing Then Return False
                Dim ruolo As String = Descrittore.RuoloAria(corrente)
                If ruolo = "application" Then Return True
                If ruolo = "grid" OrElse ruolo = "document" Then Return False
                corrente = _lettore.WalkerControlloApp.GetParentElement(corrente)
            Next
        Catch ex As Exception
            _lettore.ScriviLogApp("AiutoWhatsApp.EMessaggio: " & ex.Message)
        End Try
        Return False
    End Function

    Public Function TestoMessaggio(riga As IUIAutomationElement) As String
        Dim uscente As Boolean
        Return TestoMessaggio(riga, uscente)
    End Function

    ''' <summary>
    ''' Il testo pulito di un messaggio: i testi e le immagini con un nome, senza le icone (nomi come "msg-dblcheck") e senza ripetizioni.
    ''' Un messaggio con lo stato (inviato, consegnato, letto) è stato mandato da noi: si dice "tu" prima.
    ''' </summary>
    Public Function TestoMessaggio(riga As IUIAutomationElement, ByRef uscente As Boolean) As String
        uscente = False
        Try
            If riga Is Nothing Then Return ""
            Dim parti As New List(Of String)()
            Dim ora As String = ""
            Dim stato As String = ""
            Dim tutti As IUIAutomationElementArray = riga.FindAll(TreeScope.TreeScope_Descendants, _lettore.AutomazioneApp.CreateTrueCondition())
            Dim numero As Integer = If(tutti Is Nothing, 0, Math.Min(tutti.Length, 120))
            For i As Integer = 0 To numero - 1
                Dim e As IUIAutomationElement = tutti.GetElement(i)
                Dim tipo As Integer = Descrittore.TipoControllo(e)
                Dim pulsanteVocale As Boolean = False
                If tipo = DescrittoreElementi.ControlloPulsante Then
                    Dim n As String = Descrittore.Nome(e).ToLowerInvariant()
                    pulsanteVocale = n.Contains("vocale") OrElse n.Contains("voice") OrElse n.Contains("audio")
                End If
                If tipo <> DescrittoreElementi.ControlloTesto AndAlso tipo <> DescrittoreElementi.ControlloImmagine AndAlso Not pulsanteVocale Then Continue For
                Dim nome As String = Descrittore.Nome(e).Trim()
                If nome = "" OrElse NomeIcona.IsMatch(nome) Then Continue For
                Dim statoTrovato As String = Nothing
                If Stati.TryGetValue(nome, statoTrovato) Then
                    stato = statoTrovato
                    uscente = True
                    Continue For
                End If
                If FormatoOra.IsMatch(nome) Then
                    ora = nome
                    Continue For
                End If
                If pulsanteVocale Then nome = "messaggio vocale"
                If parti.Count > 0 AndAlso (String.Equals(parti(parti.Count - 1), nome, StringComparison.CurrentCulture) OrElse parti(parti.Count - 1).Contains(nome)) Then Continue For
                parti.Add(nome)
            Next
            Dim testo As String = String.Join(", ", parti)
            If testo = "" Then testo = Descrittore.Nome(riga).Trim()
            If testo = "" Then Return ""
            Dim risultato As New StringBuilder()
            If uscente Then risultato.Append("tu: ")
            risultato.Append(testo)
            If ora <> "" Then risultato.Append(", ").Append(ora)
            If stato <> "" Then risultato.Append(", ").Append(stato)
            Return risultato.ToString()
        Catch ex As Exception
            _lettore.ScriviLogApp("AiutoWhatsApp.TestoMessaggio: " & ex.Message)
            Return ""
        End Try
    End Function

End Class

' Il modulo dell'app WhatsApp per Windows.
Friend NotInheritable Class WhatsAppAppModule
    Inherits AppModuleLettore

    Private ReadOnly _aiuto As AiutoWhatsApp

    Public Sub New(lettore As WGLettoreSchermo, nomeApp As String)
        MyBase.New(lettore, nomeApp)
        _aiuto = New AiutoWhatsApp(lettore)
    End Sub

    Public Overrides Function AllFocus(elemento As IUIAutomationElement, testoBase As String, ultimoElemento As IUIAutomationElement) As String
        Try
            If _aiuto.EMessaggio(elemento) Then
                Dim testo As String = _aiuto.TestoMessaggio(elemento)
                If testo <> "" Then Return testo
            End If
        Catch ex As Exception
            RegistroErrori.Scrivi("WhatsAppAppModule.AllFocus", ex)
        End Try
        Return testoBase
    End Function

    Public Overrides Sub AllBattito()
        MyBase.AllBattito()
        _aiuto.Battito()
    End Sub

    Public Overrides Function ComandoApp(codice As Integer, ctrl As Boolean, maiuscolo As Boolean) As String
        Return _aiuto.Comando(codice, ctrl, maiuscolo)
    End Function

    Public Overrides Sub EseguiComandoApp(id As String)
        _aiuto.Esegui(id)
    End Sub

    Public Overrides Function DescrizioneComandoApp(id As String) As String
        Return AiutoWhatsApp.Descrizione(id)
    End Function

End Class
