'use strict';
// PhoneBox interface translations for the OctoPrint printer widget and its settings (docs/OCTOPRINT.md). The widget
// shares the Klipper printer widget's other strings (locale-zz-klipper.js). See docs/DEVELOPMENT.md for the locale checks.
// Loads after locale-zz-night.js and uses its deep merge (check-release.py parses the literal below).
window.PhoneBoxLocaleData = Object.assign(pbNightMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "s.octoprint.title": "OctoPrint printers",
      "s.octoprint.enable": "Read OctoPrint printers (for the OctoPrint printer widget)",
      "s.octoprint.hint": "For printers run by OctoPrint, such as OctoPi on a Raspberry Pi. The agent only reads the job and the temperatures over your local network, only while a widget shows it; it never sends a command, so it cannot start, stop or change a print. Enter the IP address (port 80 on OctoPi, 5000 for a hand install) and an API key from OctoPrint › Settings › Application Keys, then press Test. The key never reaches the phone. See docs/OCTOPRINT.md.",
      "s.octoprint.key": "API key",
      "s.octoprint.testOk": "Connected: OctoPrint {version}, printer {state}.",
      "w.octoprint.turnOn": "Turn on OctoPrint printers in Settings › General",
      "w.octoprint.disconnected": "Not connected",
      "w.octoprint.err.auth": "OctoPrint refused the API key. Create one in OctoPrint › Settings › Application Keys and enter it in Settings › General › OctoPrint printers.",
      "w.octoprint.err.notOctoPrint": "Something answered, but not OctoPrint. Check the port (80 on OctoPi, 5000 for a hand install)."
    }
  },
  "tr": {
    "strings": {
      "s.octoprint.title": "OctoPrint yazıcıları",
      "s.octoprint.enable": "OctoPrint yazıcılarını oku (OctoPrint yazıcısı widget'ı için)",
      "s.octoprint.hint": "Raspberry Pi üzerindeki OctoPi gibi OctoPrint ile çalışan yazıcılar için. Ajan, işi ve sıcaklıkları yalnızca yerel ağınızdan ve yalnızca bir widget onu gösterirken okur; komut göndermez, bu yüzden bir baskıyı başlatamaz, durduramaz ya da değiştiremez. IP adresini (OctoPi'de port 80, elle kurulumda 5000) ve OctoPrint › Settings › Application Keys bölümünden aldığınız API anahtarını girin, ardından Test'e basın. Anahtar telefona asla gitmez. Bkz. docs/OCTOPRINT.md.",
      "s.octoprint.key": "API anahtarı",
      "s.octoprint.testOk": "Bağlandı: OctoPrint {version}, yazıcı {state}.",
      "w.octoprint.turnOn": "Ayarlar › Genel'den OctoPrint yazıcılarını açın",
      "w.octoprint.disconnected": "Bağlı değil",
      "w.octoprint.err.auth": "OctoPrint API anahtarını reddetti. OctoPrint › Settings › Application Keys bölümünden bir anahtar oluşturup Ayarlar › Genel › OctoPrint yazıcıları'na girin.",
      "w.octoprint.err.notOctoPrint": "Bir şey yanıt verdi ama OctoPrint değil. Portu kontrol edin (OctoPi'de 80, elle kurulumda 5000)."
    },
    "catalog": {
      "OctoPrint printer": "OctoPrint yazıcısı",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Ağınızdaki OctoPrint (OctoPi) ile çalışan yazıcılar: ilerleme, kalan süre ve bitiş saati, dosya ve nozül, tabla ve kabin sıcaklıkları. Yazıcıları Ayarlar › Genel › OctoPrint yazıcıları bölümünden ekleyin (bkz. docs/OCTOPRINT.md)."
    }
  },
  "de": {
    "strings": {
      "s.octoprint.title": "OctoPrint-Drucker",
      "s.octoprint.enable": "OctoPrint-Drucker lesen (für das Widget OctoPrint-Drucker)",
      "s.octoprint.hint": "Für Drucker, die OctoPrint steuert, etwa OctoPi auf einem Raspberry Pi. Der Agent liest nur den Auftrag und die Temperaturen über dein lokales Netzwerk, und nur solange ein Widget den Drucker zeigt; er sendet nie einen Befehl und kann daher keinen Druck starten, stoppen oder ändern. Gib die IP-Adresse (Port 80 bei OctoPi, 5000 bei einer manuellen Installation) und einen API-Schlüssel aus OctoPrint › Settings › Application Keys ein und drücke dann Test. Der Schlüssel gelangt nie aufs Handy. Siehe docs/OCTOPRINT.md.",
      "s.octoprint.key": "API-Schlüssel",
      "s.octoprint.testOk": "Verbunden: OctoPrint {version}, Drucker {state}.",
      "w.octoprint.turnOn": "Schalte OctoPrint-Drucker unter Einstellungen › Allgemein ein",
      "w.octoprint.disconnected": "Nicht verbunden",
      "w.octoprint.err.auth": "OctoPrint hat den API-Schlüssel abgelehnt. Erstelle einen unter OctoPrint › Settings › Application Keys und trage ihn unter Einstellungen › Allgemein › OctoPrint-Drucker ein.",
      "w.octoprint.err.notOctoPrint": "Etwas hat geantwortet, aber nicht OctoPrint. Prüfe den Port (80 bei OctoPi, 5000 bei einer manuellen Installation)."
    },
    "catalog": {
      "OctoPrint printer": "OctoPrint-Drucker",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Drucker in deinem Netzwerk, die OctoPrint (OctoPi) steuert: Fortschritt, Restzeit und Endzeit, die Datei sowie Düsen-, Bett- und Bauraumtemperatur. Richte sie unter Einstellungen › Allgemein › OctoPrint-Drucker ein (siehe docs/OCTOPRINT.md)."
    }
  },
  "fr": {
    "strings": {
      "s.octoprint.title": "Imprimantes OctoPrint",
      "s.octoprint.enable": "Lire les imprimantes OctoPrint (pour le widget Imprimante OctoPrint)",
      "s.octoprint.hint": "Pour les imprimantes pilotées par OctoPrint, comme OctoPi sur un Raspberry Pi. L'agent lit uniquement la tâche et les températures sur votre réseau local, et seulement lorsqu'un widget l'affiche ; il n'envoie jamais de commande et ne peut donc pas démarrer, arrêter ou modifier une impression. Saisissez l'adresse IP (port 80 sur OctoPi, 5000 pour une installation manuelle) et une clé API issue de OctoPrint › Settings › Application Keys, puis appuyez sur Test. La clé n'atteint jamais le téléphone. Voir docs/OCTOPRINT.md.",
      "s.octoprint.key": "Clé API",
      "s.octoprint.testOk": "Connecté : OctoPrint {version}, imprimante {state}.",
      "w.octoprint.turnOn": "Activez les imprimantes OctoPrint dans Paramètres › Général",
      "w.octoprint.disconnected": "Non connectée",
      "w.octoprint.err.auth": "OctoPrint a refusé la clé API. Créez-en une dans OctoPrint › Settings › Application Keys et saisissez-la dans Paramètres › Général › Imprimantes OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Quelque chose a répondu, mais pas OctoPrint. Vérifiez le port (80 sur OctoPi, 5000 pour une installation manuelle)."
    },
    "catalog": {
      "OctoPrint printer": "Imprimante OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Imprimantes pilotées par OctoPrint (OctoPi) sur votre réseau : progression, temps restant et heure de fin, fichier et températures de la buse, du plateau et de l'enceinte. Configurez-les dans Paramètres › Général › Imprimantes OctoPrint (voir docs/OCTOPRINT.md)."
    }
  },
  "es": {
    "strings": {
      "s.octoprint.title": "Impresoras OctoPrint",
      "s.octoprint.enable": "Leer impresoras OctoPrint (para el widget Impresora OctoPrint)",
      "s.octoprint.hint": "Para impresoras gestionadas por OctoPrint, como OctoPi en una Raspberry Pi. El agente solo lee el trabajo y las temperaturas a través de tu red local, y solo mientras un widget la muestra; nunca envía comandos, así que no puede iniciar, detener ni cambiar una impresión. Introduce la dirección IP (puerto 80 en OctoPi, 5000 en una instalación manual) y una clave API de OctoPrint › Settings › Application Keys, y pulsa Probar. La clave nunca llega al teléfono. Consulta docs/OCTOPRINT.md.",
      "s.octoprint.key": "Clave API",
      "s.octoprint.testOk": "Conectado: OctoPrint {version}, impresora {state}.",
      "w.octoprint.turnOn": "Activa las impresoras OctoPrint en Ajustes › General",
      "w.octoprint.disconnected": "No conectada",
      "w.octoprint.err.auth": "OctoPrint rechazó la clave API. Crea una en OctoPrint › Settings › Application Keys e introdúcela en Ajustes › General › Impresoras OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Algo respondió, pero no OctoPrint. Comprueba el puerto (80 en OctoPi, 5000 en una instalación manual)."
    },
    "catalog": {
      "OctoPrint printer": "Impresora OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Impresoras gestionadas por OctoPrint (OctoPi) en tu red: progreso, tiempo restante y hora de fin, el archivo y las temperaturas de la boquilla, la cama y la cámara. Configúralas en Ajustes › General › Impresoras OctoPrint (consulta docs/OCTOPRINT.md)."
    }
  },
  "it": {
    "strings": {
      "s.octoprint.title": "Stampanti OctoPrint",
      "s.octoprint.enable": "Leggi le stampanti OctoPrint (per il widget Stampante OctoPrint)",
      "s.octoprint.hint": "Per le stampanti gestite da OctoPrint, come OctoPi su un Raspberry Pi. L'agente legge solo il lavoro e le temperature tramite la rete locale, e solo mentre un widget la mostra; non invia mai comandi, quindi non può avviare, fermare o modificare una stampa. Inserisci l'indirizzo IP (porta 80 su OctoPi, 5000 per un'installazione manuale) e una chiave API da OctoPrint › Settings › Application Keys, poi premi Test. La chiave non arriva mai al telefono. Vedi docs/OCTOPRINT.md.",
      "s.octoprint.key": "Chiave API",
      "s.octoprint.testOk": "Connesso: OctoPrint {version}, stampante {state}.",
      "w.octoprint.turnOn": "Attiva le stampanti OctoPrint in Impostazioni › Generali",
      "w.octoprint.disconnected": "Non connessa",
      "w.octoprint.err.auth": "OctoPrint ha rifiutato la chiave API. Creane una in OctoPrint › Settings › Application Keys e inseriscila in Impostazioni › Generali › Stampanti OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Ha risposto qualcosa, ma non OctoPrint. Controlla la porta (80 su OctoPi, 5000 per un'installazione manuale)."
    },
    "catalog": {
      "OctoPrint printer": "Stampante OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Stampanti gestite da OctoPrint (OctoPi) nella tua rete: avanzamento, tempo rimanente e ora di fine, il file e le temperature di ugello, piano e camera. Configurale in Impostazioni › Generali › Stampanti OctoPrint (vedi docs/OCTOPRINT.md)."
    }
  },
  "pt": {
    "strings": {
      "s.octoprint.title": "Impressoras OctoPrint",
      "s.octoprint.enable": "Ler impressoras OctoPrint (para o widget Impressora OctoPrint)",
      "s.octoprint.hint": "Para impressoras geridas pelo OctoPrint, como o OctoPi num Raspberry Pi. O agente só lê o trabalho e as temperaturas através da sua rede local, e só enquanto um widget a mostra; nunca envia comandos, por isso não pode iniciar, parar nem alterar uma impressão. Introduza o endereço IP (porta 80 no OctoPi, 5000 numa instalação manual) e uma chave API de OctoPrint › Settings › Application Keys e prima Testar. A chave nunca chega ao telemóvel. Consulte docs/OCTOPRINT.md.",
      "s.octoprint.key": "Chave API",
      "s.octoprint.testOk": "Ligado: OctoPrint {version}, impressora {state}.",
      "w.octoprint.turnOn": "Ative as impressoras OctoPrint em Definições › Geral",
      "w.octoprint.disconnected": "Não ligada",
      "w.octoprint.err.auth": "O OctoPrint recusou a chave API. Crie uma em OctoPrint › Settings › Application Keys e introduza-a em Definições › Geral › Impressoras OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Algo respondeu, mas não o OctoPrint. Verifique a porta (80 no OctoPi, 5000 numa instalação manual)."
    },
    "catalog": {
      "OctoPrint printer": "Impressora OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Impressoras geridas pelo OctoPrint (OctoPi) na sua rede: progresso, tempo restante e hora de conclusão, o ficheiro e as temperaturas do bico, da base e da câmara. Configure-as em Definições › Geral › Impressoras OctoPrint (consulte docs/OCTOPRINT.md)."
    }
  },
  "pt-BR": {
    "strings": {
      "s.octoprint.title": "Impressoras OctoPrint",
      "s.octoprint.enable": "Ler impressoras OctoPrint (para o widget Impressora OctoPrint)",
      "s.octoprint.hint": "Para impressoras controladas pelo OctoPrint, como o OctoPi em um Raspberry Pi. O agente só lê o trabalho e as temperaturas pela sua rede local, e só enquanto um widget a mostra; nunca envia comandos, então não pode iniciar, parar nem alterar uma impressão. Digite o endereço IP (porta 80 no OctoPi, 5000 em uma instalação manual) e uma chave de API de OctoPrint › Settings › Application Keys e clique em Testar. A chave nunca chega ao celular. Veja docs/OCTOPRINT.md.",
      "s.octoprint.key": "Chave de API",
      "s.octoprint.testOk": "Conectado: OctoPrint {version}, impressora {state}.",
      "w.octoprint.turnOn": "Ative as impressoras OctoPrint em Configurações › Geral",
      "w.octoprint.disconnected": "Não conectada",
      "w.octoprint.err.auth": "O OctoPrint recusou a chave de API. Crie uma em OctoPrint › Settings › Application Keys e digite-a em Configurações › Geral › Impressoras OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Algo respondeu, mas não o OctoPrint. Verifique a porta (80 no OctoPi, 5000 em uma instalação manual)."
    },
    "catalog": {
      "OctoPrint printer": "Impressora OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Impressoras controladas pelo OctoPrint (OctoPi) na sua rede: progresso, tempo restante e horário de término, o arquivo e as temperaturas do bico, da mesa e da câmara. Configure-as em Configurações › Geral › Impressoras OctoPrint (veja docs/OCTOPRINT.md)."
    }
  },
  "ro": {
    "strings": {
      "s.octoprint.title": "Imprimante OctoPrint",
      "s.octoprint.enable": "Citește imprimantele OctoPrint (pentru widgetul Imprimantă OctoPrint)",
      "s.octoprint.hint": "Pentru imprimantele controlate de OctoPrint, cum ar fi OctoPi pe un Raspberry Pi. Agentul citește doar lucrarea și temperaturile prin rețeaua locală și doar cât timp un widget o afișează; nu trimite niciodată comenzi, deci nu poate porni, opri sau modifica o imprimare. Introduceți adresa IP (portul 80 pe OctoPi, 5000 la o instalare manuală) și o cheie API din OctoPrint › Settings › Application Keys, apoi apăsați Test. Cheia nu ajunge niciodată pe telefon. Vedeți docs/OCTOPRINT.md.",
      "s.octoprint.key": "Cheie API",
      "s.octoprint.testOk": "Conectat: OctoPrint {version}, imprimanta {state}.",
      "w.octoprint.turnOn": "Activați imprimantele OctoPrint în Setări › General",
      "w.octoprint.disconnected": "Neconectată",
      "w.octoprint.err.auth": "OctoPrint a refuzat cheia API. Creați una în OctoPrint › Settings › Application Keys și introduceți-o în Setări › General › Imprimante OctoPrint.",
      "w.octoprint.err.notOctoPrint": "A răspuns ceva, dar nu OctoPrint. Verificați portul (80 pe OctoPi, 5000 la o instalare manuală)."
    },
    "catalog": {
      "OctoPrint printer": "Imprimantă OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Imprimante controlate de OctoPrint (OctoPi) din rețeaua dvs.: progres, timp rămas și ora de finalizare, fișierul și temperaturile duzei, patului și camerei. Configurați-le în Setări › General › Imprimante OctoPrint (vedeți docs/OCTOPRINT.md)."
    }
  },
  "nl": {
    "strings": {
      "s.octoprint.title": "OctoPrint-printers",
      "s.octoprint.enable": "OctoPrint-printers uitlezen (voor de widget OctoPrint-printer)",
      "s.octoprint.hint": "Voor printers die OctoPrint aanstuurt, zoals OctoPi op een Raspberry Pi. De agent leest alleen de taak en de temperaturen via je lokale netwerk, en alleen zolang een widget de printer toont; hij stuurt nooit een opdracht, dus kan geen print starten, stoppen of wijzigen. Vul het IP-adres in (poort 80 bij OctoPi, 5000 bij een handmatige installatie) en een API-sleutel uit OctoPrint › Settings › Application Keys, en druk op Test. De sleutel komt nooit op de telefoon. Zie docs/OCTOPRINT.md.",
      "s.octoprint.key": "API-sleutel",
      "s.octoprint.testOk": "Verbonden: OctoPrint {version}, printer {state}.",
      "w.octoprint.turnOn": "Zet OctoPrint-printers aan in Instellingen › Algemeen",
      "w.octoprint.disconnected": "Niet verbonden",
      "w.octoprint.err.auth": "OctoPrint weigerde de API-sleutel. Maak er een aan in OctoPrint › Settings › Application Keys en vul hem in bij Instellingen › Algemeen › OctoPrint-printers.",
      "w.octoprint.err.notOctoPrint": "Er antwoordde iets, maar niet OctoPrint. Controleer de poort (80 bij OctoPi, 5000 bij een handmatige installatie)."
    },
    "catalog": {
      "OctoPrint printer": "OctoPrint-printer",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Printers in je netwerk die OctoPrint (OctoPi) aanstuurt: voortgang, resterende tijd en eindtijd, het bestand en de temperaturen van spuitmond, bed en behuizing. Stel ze in bij Instellingen › Algemeen › OctoPrint-printers (zie docs/OCTOPRINT.md)."
    }
  },
  "pl": {
    "strings": {
      "s.octoprint.title": "Drukarki OctoPrint",
      "s.octoprint.enable": "Odczytuj drukarki OctoPrint (dla widżetu Drukarka OctoPrint)",
      "s.octoprint.hint": "Dla drukarek sterowanych przez OctoPrint, np. OctoPi na Raspberry Pi. Agent odczytuje tylko zadanie i temperatury przez sieć lokalną i tylko wtedy, gdy widżet pokazuje drukarkę; nigdy nie wysyła poleceń, więc nie może uruchomić, zatrzymać ani zmienić wydruku. Wpisz adres IP (port 80 w OctoPi, 5000 przy ręcznej instalacji) i klucz API z OctoPrint › Settings › Application Keys, a potem naciśnij Test. Klucz nigdy nie trafia na telefon. Zobacz docs/OCTOPRINT.md.",
      "s.octoprint.key": "Klucz API",
      "s.octoprint.testOk": "Połączono: OctoPrint {version}, drukarka {state}.",
      "w.octoprint.turnOn": "Włącz drukarki OctoPrint w Ustawienia › Ogólne",
      "w.octoprint.disconnected": "Niepołączona",
      "w.octoprint.err.auth": "OctoPrint odrzucił klucz API. Utwórz go w OctoPrint › Settings › Application Keys i wpisz w Ustawienia › Ogólne › Drukarki OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Coś odpowiedziało, ale nie OctoPrint. Sprawdź port (80 w OctoPi, 5000 przy ręcznej instalacji)."
    },
    "catalog": {
      "OctoPrint printer": "Drukarka OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Drukarki w Twojej sieci sterowane przez OctoPrint (OctoPi): postęp, pozostały czas i godzina zakończenia, plik oraz temperatury dyszy, stołu i komory. Skonfiguruj je w Ustawienia › Ogólne › Drukarki OctoPrint (zobacz docs/OCTOPRINT.md)."
    }
  },
  "ru": {
    "strings": {
      "s.octoprint.title": "Принтеры OctoPrint",
      "s.octoprint.enable": "Читать принтеры OctoPrint (для виджета «Принтер OctoPrint»)",
      "s.octoprint.hint": "Для принтеров под управлением OctoPrint, например OctoPi на Raspberry Pi. Агент только читает задание и температуры по локальной сети и только пока виджет показывает принтер; он никогда не отправляет команды, поэтому не может запустить, остановить или изменить печать. Введите IP-адрес (порт 80 в OctoPi, 5000 при ручной установке) и ключ API из OctoPrint › Settings › Application Keys, затем нажмите «Проверить». Ключ никогда не попадает на телефон. См. docs/OCTOPRINT.md.",
      "s.octoprint.key": "Ключ API",
      "s.octoprint.testOk": "Подключено: OctoPrint {version}, принтер {state}.",
      "w.octoprint.turnOn": "Включите принтеры OctoPrint в разделе Настройки › Общие",
      "w.octoprint.disconnected": "Не подключён",
      "w.octoprint.err.auth": "OctoPrint отклонил ключ API. Создайте ключ в OctoPrint › Settings › Application Keys и введите его в разделе Настройки › Общие › Принтеры OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Что-то ответило, но не OctoPrint. Проверьте порт (80 в OctoPi, 5000 при ручной установке)."
    },
    "catalog": {
      "OctoPrint printer": "Принтер OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Принтеры в вашей сети под управлением OctoPrint (OctoPi): прогресс, оставшееся время и время окончания, файл и температуры сопла, стола и камеры. Настройте их в разделе Настройки › Общие › Принтеры OctoPrint (см. docs/OCTOPRINT.md)."
    }
  },
  "el": {
    "strings": {
      "s.octoprint.title": "Εκτυπωτές OctoPrint",
      "s.octoprint.enable": "Ανάγνωση εκτυπωτών OctoPrint (για το widget Εκτυπωτής OctoPrint)",
      "s.octoprint.hint": "Για εκτυπωτές που ελέγχει το OctoPrint, όπως το OctoPi σε Raspberry Pi. Ο agent διαβάζει μόνο την εργασία και τις θερμοκρασίες μέσω του τοπικού δικτύου σας, και μόνο όσο ένα widget δείχνει τον εκτυπωτή· δεν στέλνει ποτέ εντολές, άρα δεν μπορεί να ξεκινήσει, να σταματήσει ή να αλλάξει μια εκτύπωση. Εισαγάγετε τη διεύθυνση IP (θύρα 80 στο OctoPi, 5000 σε χειροκίνητη εγκατάσταση) και ένα κλειδί API από το OctoPrint › Settings › Application Keys και πατήστε Δοκιμή. Το κλειδί δεν φτάνει ποτέ στο τηλέφωνο. Δείτε docs/OCTOPRINT.md.",
      "s.octoprint.key": "Κλειδί API",
      "s.octoprint.testOk": "Συνδέθηκε: OctoPrint {version}, εκτυπωτής {state}.",
      "w.octoprint.turnOn": "Ενεργοποιήστε τους εκτυπωτές OctoPrint στις Ρυθμίσεις › Γενικά",
      "w.octoprint.disconnected": "Δεν είναι συνδεδεμένος",
      "w.octoprint.err.auth": "Το OctoPrint απέρριψε το κλειδί API. Δημιουργήστε ένα στο OctoPrint › Settings › Application Keys και εισαγάγετέ το στις Ρυθμίσεις › Γενικά › Εκτυπωτές OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Κάτι απάντησε, αλλά όχι το OctoPrint. Ελέγξτε τη θύρα (80 στο OctoPi, 5000 σε χειροκίνητη εγκατάσταση)."
    },
    "catalog": {
      "OctoPrint printer": "Εκτυπωτής OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Εκτυπωτές στο δίκτυό σας που ελέγχει το OctoPrint (OctoPi): πρόοδος, υπόλοιπος χρόνος και ώρα ολοκλήρωσης, το αρχείο και οι θερμοκρασίες ακροφυσίου, πλατφόρμας και θαλάμου. Ρυθμίστε τους στις Ρυθμίσεις › Γενικά › Εκτυπωτές OctoPrint (δείτε docs/OCTOPRINT.md)."
    }
  },
  "vi": {
    "strings": {
      "s.octoprint.title": "Máy in OctoPrint",
      "s.octoprint.enable": "Đọc máy in OctoPrint (cho widget Máy in OctoPrint)",
      "s.octoprint.hint": "Dành cho máy in do OctoPrint điều khiển, ví dụ OctoPi trên Raspberry Pi. Agent chỉ đọc lệnh in và nhiệt độ qua mạng cục bộ, và chỉ khi có widget hiển thị máy in; agent không bao giờ gửi lệnh, nên không thể bắt đầu, dừng hay thay đổi bản in. Nhập địa chỉ IP (cổng 80 trên OctoPi, 5000 nếu cài thủ công) và một khóa API từ OctoPrint › Settings › Application Keys, rồi nhấn Kiểm tra. Khóa không bao giờ được gửi tới điện thoại. Xem docs/OCTOPRINT.md.",
      "s.octoprint.key": "Khóa API",
      "s.octoprint.testOk": "Đã kết nối: OctoPrint {version}, máy in {state}.",
      "w.octoprint.turnOn": "Bật máy in OctoPrint trong Cài đặt › Chung",
      "w.octoprint.disconnected": "Chưa kết nối",
      "w.octoprint.err.auth": "OctoPrint từ chối khóa API. Hãy tạo khóa trong OctoPrint › Settings › Application Keys và nhập vào Cài đặt › Chung › Máy in OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Có thiết bị phản hồi, nhưng không phải OctoPrint. Hãy kiểm tra cổng (80 trên OctoPi, 5000 nếu cài thủ công)."
    },
    "catalog": {
      "OctoPrint printer": "Máy in OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Máy in trong mạng của bạn do OctoPrint (OctoPi) điều khiển: tiến độ, thời gian còn lại và giờ hoàn thành, tệp và nhiệt độ đầu phun, bàn in và buồng in. Thiết lập trong Cài đặt › Chung › Máy in OctoPrint (xem docs/OCTOPRINT.md)."
    }
  },
  "zh": {
    "strings": {
      "s.octoprint.title": "OctoPrint 打印机",
      "s.octoprint.enable": "读取 OctoPrint 打印机（用于 OctoPrint 打印机小组件）",
      "s.octoprint.hint": "适用于由 OctoPrint 管理的打印机，例如 Raspberry Pi 上的 OctoPi。代理只通过本地网络读取打印任务和温度，并且只在有小组件显示该打印机时读取；它从不发送命令，因此无法开始、停止或更改打印。输入 IP 地址（OctoPi 为端口 80，手动安装为 5000）以及在 OctoPrint › Settings › Application Keys 中创建的 API 密钥，然后点击测试。密钥绝不会发送到手机。参见 docs/OCTOPRINT.md。",
      "s.octoprint.key": "API 密钥",
      "s.octoprint.testOk": "已连接：OctoPrint {version}，打印机 {state}。",
      "w.octoprint.turnOn": "请在 设置 › 常规 中开启 OctoPrint 打印机",
      "w.octoprint.disconnected": "未连接",
      "w.octoprint.err.auth": "OctoPrint 拒绝了该 API 密钥。请在 OctoPrint › Settings › Application Keys 中创建一个，并填入 设置 › 常规 › OctoPrint 打印机。",
      "w.octoprint.err.notOctoPrint": "有设备响应了，但不是 OctoPrint。请检查端口（OctoPi 为 80，手动安装为 5000）。"
    },
    "catalog": {
      "OctoPrint printer": "OctoPrint 打印机",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "你网络中由 OctoPrint（OctoPi）管理的打印机：进度、剩余时间和完成时间、文件以及喷嘴、热床和腔体温度。在 设置 › 常规 › OctoPrint 打印机 中设置（参见 docs/OCTOPRINT.md）。"
    }
  },
  "ja": {
    "strings": {
      "s.octoprint.title": "OctoPrint プリンター",
      "s.octoprint.enable": "OctoPrint プリンターを読み取る（OctoPrint プリンター ウィジェット用）",
      "s.octoprint.hint": "Raspberry Pi 上の OctoPi など、OctoPrint で動かしているプリンター向けです。エージェントはローカルネットワーク経由でジョブと温度だけを、ウィジェットが表示している間だけ読み取ります。コマンドは一切送らないため、印刷を開始・停止・変更することはできません。IP アドレス（OctoPi はポート 80、手動インストールは 5000）と、OctoPrint › Settings › Application Keys で作成した API キーを入力し、テストを押してください。キーがスマートフォンに送られることはありません。docs/OCTOPRINT.md を参照してください。",
      "s.octoprint.key": "API キー",
      "s.octoprint.testOk": "接続しました: OctoPrint {version}、プリンター {state}。",
      "w.octoprint.turnOn": "設定 › 一般 で OctoPrint プリンターをオンにしてください",
      "w.octoprint.disconnected": "未接続",
      "w.octoprint.err.auth": "OctoPrint が API キーを拒否しました。OctoPrint › Settings › Application Keys でキーを作成し、設定 › 一般 › OctoPrint プリンター に入力してください。",
      "w.octoprint.err.notOctoPrint": "応答はありましたが、OctoPrint ではありません。ポート（OctoPi は 80、手動インストールは 5000）を確認してください。"
    },
    "catalog": {
      "OctoPrint printer": "OctoPrint プリンター",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "ネットワーク上の OctoPrint（OctoPi）で動かしているプリンター: 進捗、残り時間と終了時刻、ファイル、ノズル・ベッド・チャンバーの温度。設定 › 一般 › OctoPrint プリンター で設定します（docs/OCTOPRINT.md を参照）。"
    }
  },
  "ko": {
    "strings": {
      "s.octoprint.title": "OctoPrint 프린터",
      "s.octoprint.enable": "OctoPrint 프린터 읽기(OctoPrint 프린터 위젯용)",
      "s.octoprint.hint": "Raspberry Pi의 OctoPi처럼 OctoPrint로 운영하는 프린터용입니다. 에이전트는 로컬 네트워크를 통해 작업과 온도만, 위젯이 프린터를 표시하는 동안에만 읽습니다. 명령을 보내지 않으므로 출력을 시작, 중지 또는 변경할 수 없습니다. IP 주소(OctoPi는 포트 80, 수동 설치는 5000)와 OctoPrint › Settings › Application Keys에서 만든 API 키를 입력한 뒤 테스트를 누르세요. 키는 휴대폰으로 전송되지 않습니다. docs/OCTOPRINT.md를 참고하세요.",
      "s.octoprint.key": "API 키",
      "s.octoprint.testOk": "연결됨: OctoPrint {version}, 프린터 {state}.",
      "w.octoprint.turnOn": "설정 › 일반에서 OctoPrint 프린터를 켜세요",
      "w.octoprint.disconnected": "연결 안 됨",
      "w.octoprint.err.auth": "OctoPrint가 API 키를 거부했습니다. OctoPrint › Settings › Application Keys에서 키를 만들어 설정 › 일반 › OctoPrint 프린터에 입력하세요.",
      "w.octoprint.err.notOctoPrint": "응답은 있었지만 OctoPrint가 아닙니다. 포트를 확인하세요(OctoPi는 80, 수동 설치는 5000)."
    },
    "catalog": {
      "OctoPrint printer": "OctoPrint 프린터",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "네트워크에서 OctoPrint(OctoPi)로 운영하는 프린터: 진행률, 남은 시간과 완료 시각, 파일, 노즐·베드·챔버 온도. 설정 › 일반 › OctoPrint 프린터에서 설정하세요(docs/OCTOPRINT.md 참고)."
    }
  },
  "id": {
    "strings": {
      "s.octoprint.title": "Printer OctoPrint",
      "s.octoprint.enable": "Baca printer OctoPrint (untuk widget Printer OctoPrint)",
      "s.octoprint.hint": "Untuk printer yang dijalankan OctoPrint, seperti OctoPi di Raspberry Pi. Agen hanya membaca pekerjaan dan suhu melalui jaringan lokal Anda, dan hanya selama widget menampilkannya; agen tidak pernah mengirim perintah, jadi tidak bisa memulai, menghentikan, atau mengubah cetakan. Masukkan alamat IP (port 80 di OctoPi, 5000 untuk instalasi manual) dan kunci API dari OctoPrint › Settings › Application Keys, lalu tekan Uji. Kunci tidak pernah sampai ke ponsel. Lihat docs/OCTOPRINT.md.",
      "s.octoprint.key": "Kunci API",
      "s.octoprint.testOk": "Terhubung: OctoPrint {version}, printer {state}.",
      "w.octoprint.turnOn": "Aktifkan printer OctoPrint di Pengaturan › Umum",
      "w.octoprint.disconnected": "Tidak terhubung",
      "w.octoprint.err.auth": "OctoPrint menolak kunci API. Buat kunci di OctoPrint › Settings › Application Keys lalu masukkan di Pengaturan › Umum › Printer OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Ada yang menjawab, tetapi bukan OctoPrint. Periksa port-nya (80 di OctoPi, 5000 untuk instalasi manual)."
    },
    "catalog": {
      "OctoPrint printer": "Printer OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Printer di jaringan Anda yang dijalankan OctoPrint (OctoPi): progres, sisa waktu dan waktu selesai, file, serta suhu nozzle, bed, dan ruang cetak. Atur di Pengaturan › Umum › Printer OctoPrint (lihat docs/OCTOPRINT.md)."
    }
  },
  "th": {
    "strings": {
      "s.octoprint.title": "เครื่องพิมพ์ OctoPrint",
      "s.octoprint.enable": "อ่านเครื่องพิมพ์ OctoPrint (สำหรับวิดเจ็ตเครื่องพิมพ์ OctoPrint)",
      "s.octoprint.hint": "สำหรับเครื่องพิมพ์ที่ควบคุมด้วย OctoPrint เช่น OctoPi บน Raspberry Pi เอเจนต์จะอ่านเฉพาะงานพิมพ์และอุณหภูมิผ่านเครือข่ายท้องถิ่น และเฉพาะขณะที่มีวิดเจ็ตแสดงเครื่องพิมพ์นั้น โดยไม่ส่งคำสั่งใด ๆ จึงไม่สามารถเริ่ม หยุด หรือเปลี่ยนงานพิมพ์ได้ ป้อนที่อยู่ IP (พอร์ต 80 บน OctoPi หรือ 5000 หากติดตั้งเอง) และคีย์ API จาก OctoPrint › Settings › Application Keys แล้วกด ทดสอบ คีย์จะไม่ถูกส่งไปยังโทรศัพท์ ดู docs/OCTOPRINT.md",
      "s.octoprint.key": "คีย์ API",
      "s.octoprint.testOk": "เชื่อมต่อแล้ว: OctoPrint {version} เครื่องพิมพ์ {state}",
      "w.octoprint.turnOn": "เปิดเครื่องพิมพ์ OctoPrint ใน การตั้งค่า › ทั่วไป",
      "w.octoprint.disconnected": "ไม่ได้เชื่อมต่อ",
      "w.octoprint.err.auth": "OctoPrint ปฏิเสธคีย์ API สร้างคีย์ใน OctoPrint › Settings › Application Keys แล้วป้อนใน การตั้งค่า › ทั่วไป › เครื่องพิมพ์ OctoPrint",
      "w.octoprint.err.notOctoPrint": "มีบางอย่างตอบกลับ แต่ไม่ใช่ OctoPrint ตรวจสอบพอร์ต (80 บน OctoPi หรือ 5000 หากติดตั้งเอง)"
    },
    "catalog": {
      "OctoPrint printer": "เครื่องพิมพ์ OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "เครื่องพิมพ์ในเครือข่ายของคุณที่ควบคุมด้วย OctoPrint (OctoPi): ความคืบหน้า เวลาที่เหลือและเวลาเสร็จ ไฟล์ และอุณหภูมิหัวฉีด ฐานพิมพ์ และห้องพิมพ์ ตั้งค่าได้ใน การตั้งค่า › ทั่วไป › เครื่องพิมพ์ OctoPrint (ดู docs/OCTOPRINT.md)"
    }
  },
  "uk": {
    "strings": {
      "s.octoprint.title": "Принтери OctoPrint",
      "s.octoprint.enable": "Читати принтери OctoPrint (для віджета «Принтер OctoPrint»)",
      "s.octoprint.hint": "Для принтерів під керуванням OctoPrint, наприклад OctoPi на Raspberry Pi. Агент лише читає завдання й температури через локальну мережу і лише поки віджет показує принтер; він ніколи не надсилає команд, тож не може запустити, зупинити чи змінити друк. Введіть IP-адресу (порт 80 в OctoPi, 5000 для ручного встановлення) і ключ API з OctoPrint › Settings › Application Keys, потім натисніть «Перевірити». Ключ ніколи не потрапляє на телефон. Див. docs/OCTOPRINT.md.",
      "s.octoprint.key": "Ключ API",
      "s.octoprint.testOk": "Підключено: OctoPrint {version}, принтер {state}.",
      "w.octoprint.turnOn": "Увімкніть принтери OctoPrint у розділі Налаштування › Загальні",
      "w.octoprint.disconnected": "Не підключено",
      "w.octoprint.err.auth": "OctoPrint відхилив ключ API. Створіть ключ в OctoPrint › Settings › Application Keys і введіть його в розділі Налаштування › Загальні › Принтери OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Щось відповіло, але це не OctoPrint. Перевірте порт (80 в OctoPi, 5000 для ручного встановлення)."
    },
    "catalog": {
      "OctoPrint printer": "Принтер OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Принтери у вашій мережі під керуванням OctoPrint (OctoPi): прогрес, залишок часу й час завершення, файл і температури сопла, столу та камери. Налаштуйте їх у розділі Налаштування › Загальні › Принтери OctoPrint (див. docs/OCTOPRINT.md)."
    }
  },
  "hi": {
    "strings": {
      "s.octoprint.title": "OctoPrint प्रिंटर",
      "s.octoprint.enable": "OctoPrint प्रिंटर पढ़ें (OctoPrint प्रिंटर विजेट के लिए)",
      "s.octoprint.hint": "OctoPrint से चलने वाले प्रिंटरों के लिए, जैसे Raspberry Pi पर OctoPi। एजेंट आपके लोकल नेटवर्क पर सिर्फ़ प्रिंट जॉब और तापमान पढ़ता है, और सिर्फ़ तब जब कोई विजेट उस प्रिंटर को दिखा रहा हो; यह कभी कोई कमांड नहीं भेजता, इसलिए प्रिंट शुरू, बंद या बदल नहीं सकता। IP पता (OctoPi पर पोर्ट 80, मैन्युअल इंस्टॉल में 5000) और OctoPrint › Settings › Application Keys से बनी API कुंजी डालें, फिर टेस्ट दबाएँ। कुंजी कभी फ़ोन तक नहीं पहुँचती। docs/OCTOPRINT.md देखें।",
      "s.octoprint.key": "API कुंजी",
      "s.octoprint.testOk": "कनेक्ट हुआ: OctoPrint {version}, प्रिंटर {state}।",
      "w.octoprint.turnOn": "सेटिंग्स › सामान्य में OctoPrint प्रिंटर चालू करें",
      "w.octoprint.disconnected": "कनेक्ट नहीं",
      "w.octoprint.err.auth": "OctoPrint ने API कुंजी अस्वीकार कर दी। OctoPrint › Settings › Application Keys में एक कुंजी बनाएँ और उसे सेटिंग्स › सामान्य › OctoPrint प्रिंटर में डालें।",
      "w.octoprint.err.notOctoPrint": "किसी ने जवाब दिया, पर वह OctoPrint नहीं है। पोर्ट जाँचें (OctoPi पर 80, मैन्युअल इंस्टॉल में 5000)।"
    },
    "catalog": {
      "OctoPrint printer": "OctoPrint प्रिंटर",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "आपके नेटवर्क पर OctoPrint (OctoPi) से चलने वाले प्रिंटर: प्रगति, बचा समय और पूरा होने का समय, फ़ाइल, और नोज़ल, बेड व चैंबर का तापमान। इन्हें सेटिंग्स › सामान्य › OctoPrint प्रिंटर में सेट करें (docs/OCTOPRINT.md देखें)।"
    }
  },
  "cs": {
    "strings": {
      "s.octoprint.title": "Tiskárny OctoPrint",
      "s.octoprint.enable": "Číst tiskárny OctoPrint (pro widget Tiskárna OctoPrint)",
      "s.octoprint.hint": "Pro tiskárny řízené přes OctoPrint, například OctoPi na Raspberry Pi. Agent čte jen úlohu a teploty přes místní síť, a jen dokud ji některý widget zobrazuje; nikdy neposílá příkazy, takže nemůže spustit, zastavit ani změnit tisk. Zadejte IP adresu (port 80 u OctoPi, 5000 u ruční instalace) a klíč API z OctoPrint › Settings › Application Keys a stiskněte Test. Klíč se nikdy nedostane do telefonu. Viz docs/OCTOPRINT.md.",
      "s.octoprint.key": "Klíč API",
      "s.octoprint.testOk": "Připojeno: OctoPrint {version}, tiskárna {state}.",
      "w.octoprint.turnOn": "Zapněte tiskárny OctoPrint v Nastavení › Obecné",
      "w.octoprint.disconnected": "Nepřipojeno",
      "w.octoprint.err.auth": "OctoPrint odmítl klíč API. Vytvořte ho v OctoPrint › Settings › Application Keys a zadejte ho v Nastavení › Obecné › Tiskárny OctoPrint.",
      "w.octoprint.err.notOctoPrint": "Něco odpovědělo, ale není to OctoPrint. Zkontrolujte port (80 u OctoPi, 5000 u ruční instalace)."
    },
    "catalog": {
      "OctoPrint printer": "Tiskárna OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "Tiskárny ve vaší síti řízené přes OctoPrint (OctoPi): průběh, zbývající čas a čas dokončení, soubor a teploty trysky, podložky a komory. Nastavte je v Nastavení › Obecné › Tiskárny OctoPrint (viz docs/OCTOPRINT.md)."
    }
  },
  "ar": {
    "strings": {
      "s.octoprint.title": "طابعات OctoPrint",
      "s.octoprint.enable": "قراءة طابعات OctoPrint (لأداة طابعة OctoPrint)",
      "s.octoprint.hint": "للطابعات التي يديرها OctoPrint، مثل OctoPi على Raspberry Pi. يقرأ الوكيل مهمة الطباعة ودرجات الحرارة فقط عبر شبكتك المحلية، وفقط أثناء عرض أداة للطابعة؛ ولا يرسل أي أمر أبدًا، لذا لا يمكنه بدء طباعة أو إيقافها أو تغييرها. أدخل عنوان IP (المنفذ 80 في OctoPi، و5000 للتثبيت اليدوي) ومفتاح API من OctoPrint › Settings › Application Keys، ثم اضغط اختبار. لا يصل المفتاح إلى الهاتف أبدًا. راجع docs/OCTOPRINT.md.",
      "s.octoprint.key": "مفتاح API",
      "s.octoprint.testOk": "تم الاتصال: OctoPrint {version}، الطابعة {state}.",
      "w.octoprint.turnOn": "شغّل طابعات OctoPrint من الإعدادات › عام",
      "w.octoprint.disconnected": "غير متصلة",
      "w.octoprint.err.auth": "رفض OctoPrint مفتاح API. أنشئ مفتاحًا من OctoPrint › Settings › Application Keys وأدخله في الإعدادات › عام › طابعات OctoPrint.",
      "w.octoprint.err.notOctoPrint": "أجاب شيء ما، لكنه ليس OctoPrint. تحقّق من المنفذ (80 في OctoPi، و5000 للتثبيت اليدوي)."
    },
    "catalog": {
      "OctoPrint printer": "طابعة OctoPrint",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "طابعات على شبكتك يديرها OctoPrint (OctoPi): التقدّم والوقت المتبقي ووقت الانتهاء والملف ودرجات حرارة الفوهة والسرير والحجرة. اضبطها من الإعدادات › عام › طابعات OctoPrint (راجع docs/OCTOPRINT.md)."
    }
  },
  "zh-Hant": {
    "strings": {
      "s.octoprint.title": "OctoPrint 印表機",
      "s.octoprint.enable": "讀取 OctoPrint 印表機（用於 OctoPrint 印表機小工具）",
      "s.octoprint.hint": "適用於由 OctoPrint 管理的印表機，例如 Raspberry Pi 上的 OctoPi。代理程式只透過區域網路讀取列印工作與溫度，而且只在有小工具顯示該印表機時讀取；它從不傳送指令，因此無法開始、停止或變更列印。輸入 IP 位址（OctoPi 為連接埠 80，手動安裝為 5000）以及在 OctoPrint › Settings › Application Keys 建立的 API 金鑰，然後按測試。金鑰絕不會傳到手機。請參閱 docs/OCTOPRINT.md。",
      "s.octoprint.key": "API 金鑰",
      "s.octoprint.testOk": "已連線：OctoPrint {version}，印表機 {state}。",
      "w.octoprint.turnOn": "請在 設定 › 一般 中開啟 OctoPrint 印表機",
      "w.octoprint.disconnected": "未連線",
      "w.octoprint.err.auth": "OctoPrint 拒絕了該 API 金鑰。請在 OctoPrint › Settings › Application Keys 建立一個，並填入 設定 › 一般 › OctoPrint 印表機。",
      "w.octoprint.err.notOctoPrint": "有裝置回應，但不是 OctoPrint。請檢查連接埠（OctoPi 為 80，手動安裝為 5000）。"
    },
    "catalog": {
      "OctoPrint printer": "OctoPrint 印表機",
      "Printers run by OctoPrint (OctoPi) on your network: progress, time left and finish time, the file and the nozzle, bed and chamber temperatures. Set them up in Settings › General › OctoPrint printers (see docs/OCTOPRINT.md).": "你網路中由 OctoPrint（OctoPi）管理的印表機：進度、剩餘時間與完成時間、檔案，以及噴嘴、熱床與腔體溫度。請在 設定 › 一般 › OctoPrint 印表機 中設定（請參閱 docs/OCTOPRINT.md）。"
    }
  }
}));
