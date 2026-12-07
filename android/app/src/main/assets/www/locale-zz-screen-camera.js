// PhoneBox interface translations for this computer's screen in the Camera widget (#1131). See docs/DEVELOPMENT.md for
// the locale checks. Merged deeply into the other packs: a plain top-level assign would replace whole language entries.
function pbScreenCameraMerge(prev, extra) {
  const next = { ...prev };
  for (const [lang, pack] of Object.entries(extra)) {
    const old = next[lang] || {};
    next[lang] = {
      ...old,
      ...(pack.strings && { strings: { ...old.strings, ...pack.strings } }),
      ...(pack.catalog && { catalog: { ...old.catalog, ...pack.catalog } }),
      ...(pack.panel && { panel: { ...old.panel, ...pack.panel } }),
    };
  }
  return next;
}
window.PhoneBoxLocaleData = Object.assign(pbScreenCameraMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "w.camera.screenOff": "Turn on “Show this computer’s screen” in Settings › General › Cameras",
      "w.camera.screenWifi": "The screen goes to the phone over USB only. Allow Wi-Fi in Settings › General › Cameras",
      "w.camera.screenLive": "Screen",
      "s.camera.desktop": "Show this computer’s screen in Camera widgets",
      "s.camera.desktopHint": "Everything on the screen reaches the phone while a Camera widget shows it: messages, passwords, notifications. The panel marks it with a pulsing “Screen” sign. Sound stays on this computer.",
      "s.camera.desktopWifi": "Also to a phone over Wi-Fi (otherwise over USB only)",
      "s.camera.addScreen": "＋ Add this computer’s screen",
      "s.camera.screenName": "This computer’s screen"
    }
  },
  "tr": {
    "strings": {
      "w.camera.screenOff": "Ayarlar › Genel › Kameralar’da “Bu bilgisayarın ekranını göster”i açın",
      "w.camera.screenWifi": "Ekran telefona yalnızca USB ile gider. Ayarlar › Genel › Kameralar’da Wi-Fi’a izin verin",
      "w.camera.screenLive": "Ekran",
      "s.camera.desktop": "Bu bilgisayarın ekranını Kamera widget’larında göster",
      "s.camera.desktopHint": "Bir Kamera widget’ı gösterdiği sürece ekrandaki her şey telefona ulaşır: mesajlar, parolalar, bildirimler. Panel bunu yanıp sönen bir “Ekran” işaretiyle belirtir. Ses bu bilgisayarda kalır.",
      "s.camera.desktopWifi": "Wi-Fi ile bağlı telefona da (yoksa yalnızca USB ile)",
      "s.camera.addScreen": "＋ Bu bilgisayarın ekranını ekle",
      "s.camera.screenName": "Bu bilgisayarın ekranı"
    }
  },
  "de": {
    "strings": {
      "w.camera.screenOff": "Schalte „Bildschirm dieses Computers zeigen“ unter Einstellungen › Allgemein › Kameras ein",
      "w.camera.screenWifi": "Der Bildschirm geht nur über USB ans Telefon. Erlaube WLAN unter Einstellungen › Allgemein › Kameras",
      "w.camera.screenLive": "Bildschirm",
      "s.camera.desktop": "Bildschirm dieses Computers in Kamera-Widgets zeigen",
      "s.camera.desktopHint": "Alles auf dem Bildschirm erreicht das Telefon, solange ein Kamera-Widget ihn zeigt: Nachrichten, Passwörter, Benachrichtigungen. Das Panel zeigt das mit einem pulsierenden „Bildschirm“-Zeichen. Der Ton bleibt auf diesem Computer.",
      "s.camera.desktopWifi": "Auch an ein Telefon über WLAN (sonst nur über USB)",
      "s.camera.addScreen": "＋ Bildschirm dieses Computers hinzufügen",
      "s.camera.screenName": "Bildschirm dieses Computers"
    }
  },
  "fr": {
    "strings": {
      "w.camera.screenOff": "Activez « Afficher l’écran de cet ordinateur » dans Paramètres › Général › Caméras",
      "w.camera.screenWifi": "L’écran ne va au téléphone que par USB. Autorisez le Wi-Fi dans Paramètres › Général › Caméras",
      "w.camera.screenLive": "Écran",
      "s.camera.desktop": "Afficher l’écran de cet ordinateur dans les widgets Caméra",
      "s.camera.desktopHint": "Tout ce qui est à l’écran arrive sur le téléphone tant qu’un widget Caméra l’affiche : messages, mots de passe, notifications. Le panneau le signale par un repère « Écran » qui clignote. Le son reste sur cet ordinateur.",
      "s.camera.desktopWifi": "Aussi vers un téléphone en Wi-Fi (sinon uniquement par USB)",
      "s.camera.addScreen": "＋ Ajouter l’écran de cet ordinateur",
      "s.camera.screenName": "Écran de cet ordinateur"
    }
  },
  "es": {
    "strings": {
      "w.camera.screenOff": "Activa «Mostrar la pantalla de este ordenador» en Ajustes › General › Cámaras",
      "w.camera.screenWifi": "La pantalla solo llega al teléfono por USB. Permite el Wi-Fi en Ajustes › General › Cámaras",
      "w.camera.screenLive": "Pantalla",
      "s.camera.desktop": "Mostrar la pantalla de este ordenador en los widgets de Cámara",
      "s.camera.desktopHint": "Todo lo que haya en la pantalla llega al teléfono mientras un widget de Cámara la muestra: mensajes, contraseñas, notificaciones. El panel lo indica con un aviso «Pantalla» que parpadea. El sonido sigue en este ordenador.",
      "s.camera.desktopWifi": "También a un teléfono por Wi-Fi (si no, solo por USB)",
      "s.camera.addScreen": "＋ Añadir la pantalla de este ordenador",
      "s.camera.screenName": "Pantalla de este ordenador"
    }
  },
  "it": {
    "strings": {
      "w.camera.screenOff": "Attiva «Mostra lo schermo di questo computer» in Impostazioni › Generali › Videocamere",
      "w.camera.screenWifi": "Lo schermo arriva al telefono solo via USB. Consenti il Wi-Fi in Impostazioni › Generali › Videocamere",
      "w.camera.screenLive": "Schermo",
      "s.camera.desktop": "Mostra lo schermo di questo computer nei widget Videocamera",
      "s.camera.desktopHint": "Tutto ciò che è sullo schermo arriva al telefono mentre un widget Videocamera lo mostra: messaggi, password, notifiche. Il pannello lo segnala con un’indicazione «Schermo» lampeggiante. L’audio resta su questo computer.",
      "s.camera.desktopWifi": "Anche a un telefono via Wi-Fi (altrimenti solo via USB)",
      "s.camera.addScreen": "＋ Aggiungi lo schermo di questo computer",
      "s.camera.screenName": "Schermo di questo computer"
    }
  },
  "pt": {
    "strings": {
      "w.camera.screenOff": "Ative “Mostrar o ecrã deste computador” em Definições › Geral › Câmaras",
      "w.camera.screenWifi": "O ecrã só vai para o telemóvel por USB. Permita o Wi-Fi em Definições › Geral › Câmaras",
      "w.camera.screenLive": "Ecrã",
      "s.camera.desktop": "Mostrar o ecrã deste computador nos widgets de Câmara",
      "s.camera.desktopHint": "Tudo o que estiver no ecrã chega ao telemóvel enquanto um widget de Câmara o mostra: mensagens, palavras-passe, notificações. O painel assinala-o com um sinal “Ecrã” a piscar. O som fica neste computador.",
      "s.camera.desktopWifi": "Também para um telemóvel por Wi-Fi (caso contrário, só por USB)",
      "s.camera.addScreen": "＋ Adicionar o ecrã deste computador",
      "s.camera.screenName": "Ecrã deste computador"
    }
  },
  "pt-BR": {
    "strings": {
      "w.camera.screenOff": "Ative “Mostrar a tela deste computador” em Configurações › Geral › Câmeras",
      "w.camera.screenWifi": "A tela só vai para o celular pelo USB. Permita o Wi-Fi em Configurações › Geral › Câmeras",
      "w.camera.screenLive": "Tela",
      "s.camera.desktop": "Mostrar a tela deste computador nos widgets de Câmera",
      "s.camera.desktopHint": "Tudo o que estiver na tela chega ao celular enquanto um widget de Câmera a mostra: mensagens, senhas, notificações. O painel indica isso com um sinal “Tela” pulsando. O som continua neste computador.",
      "s.camera.desktopWifi": "Também para um celular pelo Wi-Fi (senão, só pelo USB)",
      "s.camera.addScreen": "＋ Adicionar a tela deste computador",
      "s.camera.screenName": "Tela deste computador"
    }
  },
  "ro": {
    "strings": {
      "w.camera.screenOff": "Activează „Arată ecranul acestui computer” în Setări › General › Camere",
      "w.camera.screenWifi": "Ecranul ajunge la telefon doar prin USB. Permite Wi-Fi în Setări › General › Camere",
      "w.camera.screenLive": "Ecran",
      "s.camera.desktop": "Arată ecranul acestui computer în widgeturile Cameră",
      "s.camera.desktopHint": "Tot ce este pe ecran ajunge la telefon cât timp un widget Cameră îl arată: mesaje, parole, notificări. Panoul semnalează asta cu un semn „Ecran” care pulsează. Sunetul rămâne pe acest computer.",
      "s.camera.desktopWifi": "Și către un telefon prin Wi-Fi (altfel doar prin USB)",
      "s.camera.addScreen": "＋ Adaugă ecranul acestui computer",
      "s.camera.screenName": "Ecranul acestui computer"
    }
  },
  "nl": {
    "strings": {
      "w.camera.screenOff": "Zet ‘Het scherm van deze computer tonen’ aan bij Instellingen › Algemeen › Camera’s",
      "w.camera.screenWifi": "Het scherm gaat alleen via USB naar de telefoon. Sta wifi toe bij Instellingen › Algemeen › Camera’s",
      "w.camera.screenLive": "Scherm",
      "s.camera.desktop": "Het scherm van deze computer tonen in Camera-widgets",
      "s.camera.desktopHint": "Alles op het scherm komt op de telefoon terecht zolang een Camera-widget het toont: berichten, wachtwoorden, meldingen. Het paneel geeft dat aan met een knipperend ‘Scherm’-teken. Het geluid blijft op deze computer.",
      "s.camera.desktopWifi": "Ook naar een telefoon via wifi (anders alleen via USB)",
      "s.camera.addScreen": "＋ Het scherm van deze computer toevoegen",
      "s.camera.screenName": "Scherm van deze computer"
    }
  },
  "pl": {
    "strings": {
      "w.camera.screenOff": "Włącz „Pokazuj ekran tego komputera” w Ustawienia › Ogólne › Kamery",
      "w.camera.screenWifi": "Ekran trafia na telefon tylko przez USB. Zezwól na Wi-Fi w Ustawienia › Ogólne › Kamery",
      "w.camera.screenLive": "Ekran",
      "s.camera.desktop": "Pokazuj ekran tego komputera w widżetach Kamera",
      "s.camera.desktopHint": "Wszystko, co jest na ekranie, trafia na telefon, dopóki widżet Kamera go pokazuje: wiadomości, hasła, powiadomienia. Panel oznacza to pulsującym znakiem „Ekran”. Dźwięk zostaje na tym komputerze.",
      "s.camera.desktopWifi": "Także do telefonu przez Wi-Fi (inaczej tylko przez USB)",
      "s.camera.addScreen": "＋ Dodaj ekran tego komputera",
      "s.camera.screenName": "Ekran tego komputera"
    }
  },
  "ru": {
    "strings": {
      "w.camera.screenOff": "Включите «Показывать экран этого компьютера» в Настройки › Общие › Камеры",
      "w.camera.screenWifi": "Экран передаётся на телефон только по USB. Разрешите Wi-Fi в Настройки › Общие › Камеры",
      "w.camera.screenLive": "Экран",
      "s.camera.desktop": "Показывать экран этого компьютера в виджетах «Камера»",
      "s.camera.desktopHint": "Всё, что на экране, попадает на телефон, пока виджет «Камера» его показывает: сообщения, пароли, уведомления. Панель отмечает это мигающим знаком «Экран». Звук остаётся на этом компьютере.",
      "s.camera.desktopWifi": "Также на телефон по Wi-Fi (иначе только по USB)",
      "s.camera.addScreen": "＋ Добавить экран этого компьютера",
      "s.camera.screenName": "Экран этого компьютера"
    }
  },
  "el": {
    "strings": {
      "w.camera.screenOff": "Ενεργοποίησε το «Εμφάνιση της οθόνης αυτού του υπολογιστή» στις Ρυθμίσεις › Γενικά › Κάμερες",
      "w.camera.screenWifi": "Η οθόνη φτάνει στο τηλέφωνο μόνο μέσω USB. Επίτρεψε το Wi-Fi στις Ρυθμίσεις › Γενικά › Κάμερες",
      "w.camera.screenLive": "Οθόνη",
      "s.camera.desktop": "Εμφάνιση της οθόνης αυτού του υπολογιστή στα widget Κάμερας",
      "s.camera.desktopHint": "Ό,τι υπάρχει στην οθόνη φτάνει στο τηλέφωνο όσο ένα widget Κάμερας τη δείχνει: μηνύματα, κωδικοί, ειδοποιήσεις. Ο πίνακας το δείχνει με ένα σήμα «Οθόνη» που αναβοσβήνει. Ο ήχος μένει σε αυτόν τον υπολογιστή.",
      "s.camera.desktopWifi": "Και σε τηλέφωνο μέσω Wi-Fi (αλλιώς μόνο μέσω USB)",
      "s.camera.addScreen": "＋ Προσθήκη της οθόνης αυτού του υπολογιστή",
      "s.camera.screenName": "Οθόνη αυτού του υπολογιστή"
    }
  },
  "vi": {
    "strings": {
      "w.camera.screenOff": "Bật “Hiện màn hình của máy tính này” trong Cài đặt › Chung › Camera",
      "w.camera.screenWifi": "Màn hình chỉ được gửi tới điện thoại qua USB. Cho phép Wi-Fi trong Cài đặt › Chung › Camera",
      "w.camera.screenLive": "Màn hình",
      "s.camera.desktop": "Hiện màn hình của máy tính này trong widget Camera",
      "s.camera.desktopHint": "Mọi thứ trên màn hình đều tới điện thoại khi một widget Camera đang hiện nó: tin nhắn, mật khẩu, thông báo. Bảng điều khiển đánh dấu bằng biểu tượng “Màn hình” nhấp nháy. Âm thanh vẫn phát trên máy tính này.",
      "s.camera.desktopWifi": "Cả tới điện thoại qua Wi-Fi (nếu không thì chỉ qua USB)",
      "s.camera.addScreen": "＋ Thêm màn hình của máy tính này",
      "s.camera.screenName": "Màn hình của máy tính này"
    }
  },
  "zh": {
    "strings": {
      "w.camera.screenOff": "请在 设置 › 常规 › 摄像头 中开启“在摄像头小组件中显示这台电脑的屏幕”",
      "w.camera.screenWifi": "屏幕只通过 USB 发送到手机。请在 设置 › 常规 › 摄像头 中允许 Wi-Fi",
      "w.camera.screenLive": "屏幕",
      "s.camera.desktop": "在摄像头小组件中显示这台电脑的屏幕",
      "s.camera.desktopHint": "只要摄像头小组件在显示屏幕，屏幕上的一切都会传到手机：消息、密码、通知。面板会用闪烁的“屏幕”标记提示。声音仍在这台电脑上播放。",
      "s.camera.desktopWifi": "也通过 Wi-Fi 发送到手机（否则仅通过 USB）",
      "s.camera.addScreen": "＋ 添加这台电脑的屏幕",
      "s.camera.screenName": "这台电脑的屏幕"
    }
  },
  "ja": {
    "strings": {
      "w.camera.screenOff": "設定 › 一般 › カメラで「このコンピューターの画面を表示」をオンにしてください",
      "w.camera.screenWifi": "画面は USB 経由でのみスマートフォンに送られます。設定 › 一般 › カメラで Wi-Fi を許可してください",
      "w.camera.screenLive": "画面",
      "s.camera.desktop": "このコンピューターの画面をカメラウィジェットに表示",
      "s.camera.desktopHint": "カメラウィジェットが画面を表示している間、画面上のすべて（メッセージ、パスワード、通知）がスマートフォンに届きます。パネルには点滅する「画面」マークが表示されます。音はこのコンピューターで鳴ったままです。",
      "s.camera.desktopWifi": "Wi-Fi 経由のスマートフォンにも送る（オフなら USB のみ）",
      "s.camera.addScreen": "＋ このコンピューターの画面を追加",
      "s.camera.screenName": "このコンピューターの画面"
    }
  },
  "ko": {
    "strings": {
      "w.camera.screenOff": "설정 › 일반 › 카메라에서 '이 컴퓨터의 화면 표시'를 켜세요",
      "w.camera.screenWifi": "화면은 USB로만 휴대폰에 전송됩니다. 설정 › 일반 › 카메라에서 Wi-Fi를 허용하세요",
      "w.camera.screenLive": "화면",
      "s.camera.desktop": "이 컴퓨터의 화면을 카메라 위젯에 표시",
      "s.camera.desktopHint": "카메라 위젯이 화면을 보여 주는 동안 화면의 모든 내용(메시지, 비밀번호, 알림)이 휴대폰으로 전송됩니다. 패널에는 깜박이는 '화면' 표시가 나타납니다. 소리는 이 컴퓨터에서 계속 나옵니다.",
      "s.camera.desktopWifi": "Wi-Fi로 연결된 휴대폰에도 전송(아니면 USB로만)",
      "s.camera.addScreen": "＋ 이 컴퓨터의 화면 추가",
      "s.camera.screenName": "이 컴퓨터의 화면"
    }
  },
  "id": {
    "strings": {
      "w.camera.screenOff": "Aktifkan “Tampilkan layar komputer ini” di Pengaturan › Umum › Kamera",
      "w.camera.screenWifi": "Layar hanya dikirim ke ponsel lewat USB. Izinkan Wi-Fi di Pengaturan › Umum › Kamera",
      "w.camera.screenLive": "Layar",
      "s.camera.desktop": "Tampilkan layar komputer ini di widget Kamera",
      "s.camera.desktopHint": "Semua yang ada di layar sampai ke ponsel selama widget Kamera menampilkannya: pesan, kata sandi, notifikasi. Panel menandainya dengan tanda “Layar” yang berkedip. Suara tetap di komputer ini.",
      "s.camera.desktopWifi": "Juga ke ponsel lewat Wi-Fi (jika tidak, hanya lewat USB)",
      "s.camera.addScreen": "＋ Tambahkan layar komputer ini",
      "s.camera.screenName": "Layar komputer ini"
    }
  },
  "th": {
    "strings": {
      "w.camera.screenOff": "เปิด “แสดงหน้าจอของคอมพิวเตอร์นี้” ใน ตั้งค่า › ทั่วไป › กล้อง",
      "w.camera.screenWifi": "หน้าจอจะส่งไปยังโทรศัพท์ผ่าน USB เท่านั้น อนุญาต Wi-Fi ได้ใน ตั้งค่า › ทั่วไป › กล้อง",
      "w.camera.screenLive": "หน้าจอ",
      "s.camera.desktop": "แสดงหน้าจอของคอมพิวเตอร์นี้ในวิดเจ็ตกล้อง",
      "s.camera.desktopHint": "ทุกอย่างบนหน้าจอจะไปถึงโทรศัพท์ขณะที่วิดเจ็ตกล้องแสดงหน้าจออยู่ ทั้งข้อความ รหัสผ่าน และการแจ้งเตือน แผงจะแสดงเครื่องหมาย “หน้าจอ” กะพริบไว้ เสียงยังคงเล่นบนคอมพิวเตอร์นี้",
      "s.camera.desktopWifi": "ส่งไปยังโทรศัพท์ผ่าน Wi-Fi ด้วย (ไม่เช่นนั้นผ่าน USB เท่านั้น)",
      "s.camera.addScreen": "＋ เพิ่มหน้าจอของคอมพิวเตอร์นี้",
      "s.camera.screenName": "หน้าจอของคอมพิวเตอร์นี้"
    }
  },
  "uk": {
    "strings": {
      "w.camera.screenOff": "Увімкніть «Показувати екран цього комп’ютера» у Параметри › Загальне › Фотоапарати",
      "w.camera.screenWifi": "Екран передається на телефон лише через USB. Дозвольте Wi-Fi у Параметри › Загальне › Фотоапарати",
      "w.camera.screenLive": "Екран",
      "s.camera.desktop": "Показувати екран цього комп’ютера у віджетах «Камера»",
      "s.camera.desktopHint": "Усе, що на екрані, потрапляє на телефон, поки віджет «Камера» його показує: повідомлення, паролі, сповіщення. Панель позначає це блимаючим знаком «Екран». Звук лишається на цьому комп’ютері.",
      "s.camera.desktopWifi": "Також на телефон через Wi-Fi (інакше лише через USB)",
      "s.camera.addScreen": "＋ Додати екран цього комп’ютера",
      "s.camera.screenName": "Екран цього комп’ютера"
    }
  },
  "hi": {
    "strings": {
      "w.camera.screenOff": "विन्यास › सामान्य › कैमरा में “इस कम्प्यूटर की स्क्रीन दिखाएँ” चालू करें",
      "w.camera.screenWifi": "स्क्रीन फ़ोन पर केवल USB से जाती है। विन्यास › सामान्य › कैमरा में Wi-Fi की अनुमति दें",
      "w.camera.screenLive": "स्क्रीन",
      "s.camera.desktop": "इस कम्प्यूटर की स्क्रीन कैमरा विजेट में दिखाएँ",
      "s.camera.desktopHint": "जब तक कोई कैमरा विजेट स्क्रीन दिखाता है, स्क्रीन पर मौजूद सब कुछ फ़ोन तक पहुँचता है: संदेश, पासवर्ड, सूचनाएँ। पैनल इसे टिमटिमाते “स्क्रीन” चिह्न से दिखाता है। आवाज़ इसी कम्प्यूटर पर रहती है।",
      "s.camera.desktopWifi": "Wi-Fi से जुड़े फ़ोन पर भी (वरना केवल USB से)",
      "s.camera.addScreen": "＋ इस कम्प्यूटर की स्क्रीन जोड़ें",
      "s.camera.screenName": "इस कम्प्यूटर की स्क्रीन"
    }
  },
  "cs": {
    "strings": {
      "w.camera.screenOff": "Zapněte „Zobrazovat obrazovku tohoto počítače“ v Nastavení › Obecné › Kamery",
      "w.camera.screenWifi": "Obrazovka jde do telefonu jen přes USB. Povolte Wi-Fi v Nastavení › Obecné › Kamery",
      "w.camera.screenLive": "Obrazovka",
      "s.camera.desktop": "Zobrazovat obrazovku tohoto počítače ve widgetech Kamera",
      "s.camera.desktopHint": "Vše, co je na obrazovce, se dostane do telefonu, dokud ji widget Kamera zobrazuje: zprávy, hesla, oznámení. Panel to označuje blikajícím znakem „Obrazovka“. Zvuk zůstává na tomto počítači.",
      "s.camera.desktopWifi": "Také do telefonu přes Wi-Fi (jinak jen přes USB)",
      "s.camera.addScreen": "＋ Přidat obrazovku tohoto počítače",
      "s.camera.screenName": "Obrazovka tohoto počítače"
    }
  },
  "ar": {
    "strings": {
      "w.camera.screenOff": "فعّل «عرض شاشة هذا الحاسوب» في الإعدادات › العامة › الكاميرات",
      "w.camera.screenWifi": "تصل الشاشة إلى الهاتف عبر USB فقط. اسمح بشبكة Wi-Fi في الإعدادات › العامة › الكاميرات",
      "w.camera.screenLive": "الشاشة",
      "s.camera.desktop": "عرض شاشة هذا الحاسوب في أدوات الكاميرا",
      "s.camera.desktopHint": "كل ما على الشاشة يصل إلى الهاتف ما دامت أداة الكاميرا تعرضها: الرسائل وكلمات المرور والإشعارات. وتُظهر اللوحة ذلك بعلامة «الشاشة» وامضة. ويبقى الصوت على هذا الحاسوب.",
      "s.camera.desktopWifi": "وإلى هاتف عبر Wi-Fi أيضًا (وإلا فعبر USB فقط)",
      "s.camera.addScreen": "＋ إضافة شاشة هذا الحاسوب",
      "s.camera.screenName": "شاشة هذا الحاسوب"
    }
  },
  "zh-Hant": {
    "strings": {
      "w.camera.screenOff": "請在 設定 › 一般 › 攝影機 中開啟「在攝影機小工具中顯示這台電腦的螢幕」",
      "w.camera.screenWifi": "螢幕只透過 USB 傳到手機。請在 設定 › 一般 › 攝影機 中允許 Wi-Fi",
      "w.camera.screenLive": "螢幕",
      "s.camera.desktop": "在攝影機小工具中顯示這台電腦的螢幕",
      "s.camera.desktopHint": "只要攝影機小工具在顯示螢幕，螢幕上的一切都會傳到手機：訊息、密碼、通知。面板會以閃爍的「螢幕」標記提示。聲音仍在這台電腦上播放。",
      "s.camera.desktopWifi": "也透過 Wi-Fi 傳到手機（否則僅透過 USB）",
      "s.camera.addScreen": "＋ 新增這台電腦的螢幕",
      "s.camera.screenName": "這台電腦的螢幕"
    }
  }
}));
