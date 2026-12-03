// PhoneBox interface translations for the night screen's flashlight (#369). See docs/DEVELOPMENT.md for the locale checks.
// Loads after locale-zz-night.js and uses its deep merge, for the same reason (check-release.py parses the literal below).
window.PhoneBoxLocaleData = Object.assign(pbNightMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "s.night.torch": "Flashlight on the night screen",
      "s.night.torch.off": "Off",
      "s.night.torch.flash": "Phone flash (white screen if it has none)",
      "s.night.torch.screen": "White screen",
      "s.night.torchMin": "Turn it off after (minutes)",
      "panel.torch": "Flashlight",
      "panel.torchOff": "Tap to turn off the flashlight"
    }
  },
  "tr": {
    "strings": {
      "s.night.torch": "Gece ekranında el feneri",
      "s.night.torch.off": "Kapalı",
      "s.night.torch.flash": "Telefon flaşı (yoksa beyaz ekran)",
      "s.night.torch.screen": "Beyaz ekran",
      "s.night.torchMin": "Şu süre sonra kapat (dakika)",
      "panel.torch": "El feneri",
      "panel.torchOff": "El fenerini kapatmak için dokunun"
    }
  },
  "de": {
    "strings": {
      "s.night.torch": "Taschenlampe auf dem Nachtbildschirm",
      "s.night.torch.off": "Aus",
      "s.night.torch.flash": "Blitz des Telefons (weißer Bildschirm, falls keiner vorhanden)",
      "s.night.torch.screen": "Weißer Bildschirm",
      "s.night.torchMin": "Ausschalten nach (Minuten)",
      "panel.torch": "Taschenlampe",
      "panel.torchOff": "Tippen, um die Taschenlampe auszuschalten"
    }
  },
  "fr": {
    "strings": {
      "s.night.torch": "Lampe torche sur l’écran de nuit",
      "s.night.torch.off": "Désactivée",
      "s.night.torch.flash": "Flash du téléphone (écran blanc s’il n’en a pas)",
      "s.night.torch.screen": "Écran blanc",
      "s.night.torchMin": "L’éteindre après (minutes)",
      "panel.torch": "Lampe torche",
      "panel.torchOff": "Touchez pour éteindre la lampe torche"
    }
  },
  "es": {
    "strings": {
      "s.night.torch": "Linterna en la pantalla nocturna",
      "s.night.torch.off": "Desactivada",
      "s.night.torch.flash": "Flash del teléfono (pantalla blanca si no tiene)",
      "s.night.torch.screen": "Pantalla blanca",
      "s.night.torchMin": "Apagarla tras (minutos)",
      "panel.torch": "Linterna",
      "panel.torchOff": "Toca para apagar la linterna"
    }
  },
  "it": {
    "strings": {
      "s.night.torch": "Torcia sulla schermata notturna",
      "s.night.torch.off": "Disattivata",
      "s.night.torch.flash": "Flash del telefono (schermo bianco se non c’è)",
      "s.night.torch.screen": "Schermo bianco",
      "s.night.torchMin": "Spegnila dopo (minuti)",
      "panel.torch": "Torcia",
      "panel.torchOff": "Tocca per spegnere la torcia"
    }
  },
  "pt": {
    "strings": {
      "s.night.torch": "Lanterna no ecrã noturno",
      "s.night.torch.off": "Desligada",
      "s.night.torch.flash": "Flash do telemóvel (ecrã branco se não tiver)",
      "s.night.torch.screen": "Ecrã branco",
      "s.night.torchMin": "Desligar após (minutos)",
      "panel.torch": "Lanterna",
      "panel.torchOff": "Toque para desligar a lanterna"
    }
  },
  "pt-BR": {
    "strings": {
      "s.night.torch": "Lanterna na tela noturna",
      "s.night.torch.off": "Desligada",
      "s.night.torch.flash": "Flash do celular (tela branca se não tiver)",
      "s.night.torch.screen": "Tela branca",
      "s.night.torchMin": "Desligar após (minutos)",
      "panel.torch": "Lanterna",
      "panel.torchOff": "Toque para desligar a lanterna"
    }
  },
  "ro": {
    "strings": {
      "s.night.torch": "Lanternă pe ecranul de noapte",
      "s.night.torch.off": "Oprită",
      "s.night.torch.flash": "Blițul telefonului (ecran alb dacă nu are)",
      "s.night.torch.screen": "Ecran alb",
      "s.night.torchMin": "Oprește-o după (minute)",
      "panel.torch": "Lanternă",
      "panel.torchOff": "Atingeți pentru a opri lanterna"
    }
  },
  "nl": {
    "strings": {
      "s.night.torch": "Zaklamp op het nachtscherm",
      "s.night.torch.off": "Uit",
      "s.night.torch.flash": "Flitser van de telefoon (wit scherm als die er niet is)",
      "s.night.torch.screen": "Wit scherm",
      "s.night.torchMin": "Uitzetten na (minuten)",
      "panel.torch": "Zaklamp",
      "panel.torchOff": "Tik om de zaklamp uit te zetten"
    }
  },
  "pl": {
    "strings": {
      "s.night.torch": "Latarka na ekranie nocnym",
      "s.night.torch.off": "Wyłączona",
      "s.night.torch.flash": "Lampa błyskowa telefonu (biały ekran, jeśli jej brak)",
      "s.night.torch.screen": "Biały ekran",
      "s.night.torchMin": "Wyłącz po (minutach)",
      "panel.torch": "Latarka",
      "panel.torchOff": "Dotknij, aby wyłączyć latarkę"
    }
  },
  "ru": {
    "strings": {
      "s.night.torch": "Фонарик на ночном экране",
      "s.night.torch.off": "Выключен",
      "s.night.torch.flash": "Вспышка телефона (белый экран, если её нет)",
      "s.night.torch.screen": "Белый экран",
      "s.night.torchMin": "Выключить через (минут)",
      "panel.torch": "Фонарик",
      "panel.torchOff": "Нажмите, чтобы выключить фонарик"
    }
  },
  "el": {
    "strings": {
      "s.night.torch": "Φακός στην οθόνη νύχτας",
      "s.night.torch.off": "Ανενεργός",
      "s.night.torch.flash": "Φλας τηλεφώνου (λευκή οθόνη αν δεν υπάρχει)",
      "s.night.torch.screen": "Λευκή οθόνη",
      "s.night.torchMin": "Απενεργοποίηση μετά από (λεπτά)",
      "panel.torch": "Φακός",
      "panel.torchOff": "Πατήστε για να σβήσει ο φακός"
    }
  },
  "vi": {
    "strings": {
      "s.night.torch": "Đèn pin trên màn hình ban đêm",
      "s.night.torch.off": "Tắt",
      "s.night.torch.flash": "Đèn flash điện thoại (màn hình trắng nếu không có)",
      "s.night.torch.screen": "Màn hình trắng",
      "s.night.torchMin": "Tự tắt sau (phút)",
      "panel.torch": "Đèn pin",
      "panel.torchOff": "Chạm để tắt đèn pin"
    }
  },
  "zh": {
    "strings": {
      "s.night.torch": "夜间屏幕上的手电筒",
      "s.night.torch.off": "关闭",
      "s.night.torch.flash": "手机闪光灯（没有则显示白屏）",
      "s.night.torch.screen": "白屏",
      "s.night.torchMin": "自动关闭时间（分钟）",
      "panel.torch": "手电筒",
      "panel.torchOff": "轻触关闭手电筒"
    }
  },
  "ja": {
    "strings": {
      "s.night.torch": "夜間画面の懐中電灯",
      "s.night.torch.off": "オフ",
      "s.night.torch.flash": "スマホのフラッシュ（ない場合は白い画面）",
      "s.night.torch.screen": "白い画面",
      "s.night.torchMin": "自動でオフにするまで（分）",
      "panel.torch": "懐中電灯",
      "panel.torchOff": "タップして懐中電灯をオフ"
    }
  },
  "ko": {
    "strings": {
      "s.night.torch": "야간 화면의 손전등",
      "s.night.torch.off": "끄기",
      "s.night.torch.flash": "휴대폰 플래시 (없으면 흰 화면)",
      "s.night.torch.screen": "흰 화면",
      "s.night.torchMin": "자동으로 끄기까지 (분)",
      "panel.torch": "손전등",
      "panel.torchOff": "탭하여 손전등 끄기"
    }
  },
  "id": {
    "strings": {
      "s.night.torch": "Senter di layar malam",
      "s.night.torch.off": "Mati",
      "s.night.torch.flash": "Lampu kilat ponsel (layar putih jika tidak ada)",
      "s.night.torch.screen": "Layar putih",
      "s.night.torchMin": "Matikan setelah (menit)",
      "panel.torch": "Senter",
      "panel.torchOff": "Ketuk untuk mematikan senter"
    }
  },
  "th": {
    "strings": {
      "s.night.torch": "ไฟฉายบนหน้าจอกลางคืน",
      "s.night.torch.off": "ปิด",
      "s.night.torch.flash": "แฟลชของโทรศัพท์ (หน้าจอสีขาวถ้าไม่มี)",
      "s.night.torch.screen": "หน้าจอสีขาว",
      "s.night.torchMin": "ปิดอัตโนมัติหลังจาก (นาที)",
      "panel.torch": "ไฟฉาย",
      "panel.torchOff": "แตะเพื่อปิดไฟฉาย"
    }
  },
  "uk": {
    "strings": {
      "s.night.torch": "Ліхтарик на нічному екрані",
      "s.night.torch.off": "Вимкнено",
      "s.night.torch.flash": "Спалах телефона (білий екран, якщо його немає)",
      "s.night.torch.screen": "Білий екран",
      "s.night.torchMin": "Вимкнути через (хвилин)",
      "panel.torch": "Ліхтарик",
      "panel.torchOff": "Торкніться, щоб вимкнути ліхтарик"
    }
  },
  "hi": {
    "strings": {
      "s.night.torch": "रात्रि स्क्रीन पर टॉर्च",
      "s.night.torch.off": "बंद",
      "s.night.torch.flash": "फ़ोन का फ़्लैश (न हो तो सफ़ेद स्क्रीन)",
      "s.night.torch.screen": "सफ़ेद स्क्रीन",
      "s.night.torchMin": "इतने मिनट बाद बंद करें",
      "panel.torch": "टॉर्च",
      "panel.torchOff": "टॉर्च बंद करने के लिए टैप करें"
    }
  },
  "cs": {
    "strings": {
      "s.night.torch": "Svítilna na nočním displeji",
      "s.night.torch.off": "Vypnuto",
      "s.night.torch.flash": "Blesk telefonu (bílá obrazovka, pokud ho nemá)",
      "s.night.torch.screen": "Bílá obrazovka",
      "s.night.torchMin": "Vypnout po (minutách)",
      "panel.torch": "Svítilna",
      "panel.torchOff": "Klepnutím svítilnu vypnete"
    }
  },
  "ar": {
    "strings": {
      "s.night.torch": "مصباح يدوي على الشاشة الليلية",
      "s.night.torch.off": "متوقف",
      "s.night.torch.flash": "فلاش الهاتف (شاشة بيضاء إن لم يوجد)",
      "s.night.torch.screen": "شاشة بيضاء",
      "s.night.torchMin": "إيقافه بعد (دقائق)",
      "panel.torch": "مصباح يدوي",
      "panel.torchOff": "اضغط لإطفاء المصباح"
    }
  },
  "zh-Hant": {
    "strings": {
      "s.night.torch": "夜間螢幕上的手電筒",
      "s.night.torch.off": "關閉",
      "s.night.torch.flash": "手機閃光燈（沒有則顯示白色螢幕）",
      "s.night.torch.screen": "白色螢幕",
      "s.night.torchMin": "自動關閉時間（分鐘）",
      "panel.torch": "手電筒",
      "panel.torchOff": "輕觸以關閉手電筒"
    }
  }
}));
