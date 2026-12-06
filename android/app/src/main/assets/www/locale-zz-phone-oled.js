// PhoneBox interface translations for per-device screen protection overrides (Settings › Phones). See docs/DEVELOPMENT.md for the locale checks.
// Loads after locale-zz-night.js and uses its deep merge (check-release.py parses the literal below).
window.PhoneBoxLocaleData = Object.assign(pbNightMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "s.oled.perDeviceHint": "Each device can override these (Settings › Phones).",
      "s.phones.idleDim": "Dim when idle (minutes)",
      "s.phones.idleDimHint": "0 = never; blank = same as all devices",
      "s.phones.pixelShift": "Pixel shift",
      "s.phones.on": "On",
      "s.phones.off": "Off"
    }
  },
  "tr": {
    "strings": {
      "s.oled.perDeviceHint": "Her cihaz bunları ayrı ayarlayabilir (Ayarlar › Telefonlar).",
      "s.phones.idleDim": "Boşta karartma (dakika)",
      "s.phones.idleDimHint": "0 = asla; boş = tüm cihazlarla aynı",
      "s.phones.pixelShift": "Piksel kaydırma",
      "s.phones.on": "Açık",
      "s.phones.off": "Kapalı"
    }
  },
  "de": {
    "strings": {
      "s.oled.perDeviceHint": "Jedes Gerät kann dies einzeln überschreiben (Einstellungen › Telefone).",
      "s.phones.idleDim": "Bei Inaktivität dimmen (Minuten)",
      "s.phones.idleDimHint": "0 = nie; leer = wie bei allen Geräten",
      "s.phones.pixelShift": "Pixelverschiebung",
      "s.phones.on": "Ein",
      "s.phones.off": "Aus"
    }
  },
  "fr": {
    "strings": {
      "s.oled.perDeviceHint": "Chaque appareil peut remplacer ces réglages (Paramètres › Téléphones).",
      "s.phones.idleDim": "Assombrir si inactif (minutes)",
      "s.phones.idleDimHint": "0 = jamais ; vide = comme pour tous les appareils",
      "s.phones.pixelShift": "Décalage des pixels",
      "s.phones.on": "Activé",
      "s.phones.off": "Désactivé"
    }
  },
  "es": {
    "strings": {
      "s.oled.perDeviceHint": "Cada dispositivo puede anular estos ajustes (Ajustes › Teléfonos).",
      "s.phones.idleDim": "Atenuar al estar inactivo (minutos)",
      "s.phones.idleDimHint": "0 = nunca; vacío = igual que en todos los dispositivos",
      "s.phones.pixelShift": "Desplazamiento de píxeles",
      "s.phones.on": "Activado",
      "s.phones.off": "Desactivado"
    }
  },
  "it": {
    "strings": {
      "s.oled.perDeviceHint": "Ogni dispositivo può sovrascrivere queste opzioni (Impostazioni › Telefoni).",
      "s.phones.idleDim": "Oscura se inattivo (minuti)",
      "s.phones.idleDimHint": "0 = mai; vuoto = come per tutti i dispositivi",
      "s.phones.pixelShift": "Spostamento pixel",
      "s.phones.on": "Attivo",
      "s.phones.off": "Disattivo"
    }
  },
  "pt": {
    "strings": {
      "s.oled.perDeviceHint": "Cada dispositivo pode substituir estas definições (Definições › Telefones).",
      "s.phones.idleDim": "Escurecer quando inativo (minutos)",
      "s.phones.idleDimHint": "0 = nunca; vazio = igual a todos os dispositivos",
      "s.phones.pixelShift": "Deslocação de píxeis",
      "s.phones.on": "Ligado",
      "s.phones.off": "Desligado"
    }
  },
  "pt-BR": {
    "strings": {
      "s.oled.perDeviceHint": "Cada dispositivo pode substituir estas opções (Configurações › Telefones).",
      "s.phones.idleDim": "Escurecer quando inativo (minutos)",
      "s.phones.idleDimHint": "0 = nunca; vazio = igual a todos os dispositivos",
      "s.phones.pixelShift": "Deslocamento de pixels",
      "s.phones.on": "Ativado",
      "s.phones.off": "Desativado"
    }
  },
  "ro": {
    "strings": {
      "s.oled.perDeviceHint": "Fiecare dispozitiv poate suprascrie aceste setări (Setări › Telefoane).",
      "s.phones.idleDim": "Întunecare la inactivitate (minute)",
      "s.phones.idleDimHint": "0 = niciodată; gol = la fel ca la toate dispozitivele",
      "s.phones.pixelShift": "Deplasare pixeli",
      "s.phones.on": "Pornit",
      "s.phones.off": "Oprit"
    }
  },
  "nl": {
    "strings": {
      "s.oled.perDeviceHint": "Elk apparaat kan deze instellingen overschrijven (Instellingen › Telefoons).",
      "s.phones.idleDim": "Dimmen bij inactiviteit (minuten)",
      "s.phones.idleDimHint": "0 = nooit; leeg = gelijk aan alle apparaten",
      "s.phones.pixelShift": "Pixelverschuiving",
      "s.phones.on": "Aan",
      "s.phones.off": "Uit"
    }
  },
  "pl": {
    "strings": {
      "s.oled.perDeviceHint": "Każde urządzenie może nadpisać te ustawienia (Ustawienia › Telefony).",
      "s.phones.idleDim": "Przyciemnianie bezczynności (minuty)",
      "s.phones.idleDimHint": "0 = nigdy; puste = tak jak na wszystkich urządzeniach",
      "s.phones.pixelShift": "Przesunięcie pikseli",
      "s.phones.on": "Włączone",
      "s.phones.off": "Wyłączone"
    }
  },
  "ru": {
    "strings": {
      "s.oled.perDeviceHint": "Каждое устройство может задать своё значение (Настройки › Телефоны).",
      "s.phones.idleDim": "Затемнение при простое (минуты)",
      "s.phones.idleDimHint": "0 = никогда; пусто = как на всех устройствах",
      "s.phones.pixelShift": "Сдвиг пикселей",
      "s.phones.on": "Вкл.",
      "s.phones.off": "Выкл."
    }
  },
  "el": {
    "strings": {
      "s.oled.perDeviceHint": "Κάθε συσκευή μπορεί να παρακάμψει αυτές τις ρυθμίσεις (Ρυθμίσεις › Τηλέφωνα).",
      "s.phones.idleDim": "Μείωση φωτεινότητας σε αδράνεια (λεπτά)",
      "s.phones.idleDimHint": "0 = ποτέ· κενό = ίδιο με όλες τις συσκευές",
      "s.phones.pixelShift": "Μετατόπιση εικονοστοιχείων",
      "s.phones.on": "Ενεργό",
      "s.phones.off": "Ανενεργό"
    }
  },
  "vi": {
    "strings": {
      "s.oled.perDeviceHint": "Mỗi thiết bị có thể ghi đè tùy chọn này (Cài đặt › Điện thoại).",
      "s.phones.idleDim": "Làm mờ khi rảnh (phút)",
      "s.phones.idleDimHint": "0 = không bao giờ; để trống = giống mọi thiết bị",
      "s.phones.pixelShift": "Dịch chuyển điểm ảnh",
      "s.phones.on": "Bật",
      "s.phones.off": "Tắt"
    }
  },
  "zh": {
    "strings": {
      "s.oled.perDeviceHint": "每台设备都可单独覆盖这两项（设置 › 设备）。",
      "s.phones.idleDim": "空闲自动调暗（分钟）",
      "s.phones.idleDimHint": "0 = 从不；留空 = 跟随全局设置",
      "s.phones.pixelShift": "像素防烧屏位移",
      "s.phones.on": "开启",
      "s.phones.off": "关闭"
    }
  },
  "ja": {
    "strings": {
      "s.oled.perDeviceHint": "デバイスごとに個別に上書きできます（設定 › デバイス）。",
      "s.phones.idleDim": "待機時の減光（分）",
      "s.phones.idleDimHint": "0 = しない・空欄 = 全デバイスと同じ",
      "s.phones.pixelShift": "ピクセルシフト",
      "s.phones.on": "オン",
      "s.phones.off": "オフ"
    }
  },
  "ko": {
    "strings": {
      "s.oled.perDeviceHint": "각 기기에서 개별적으로 덮어쓸 수 있습니다(설정 › 기기).",
      "s.phones.idleDim": "유휴 시 어둡게(분)",
      "s.phones.idleDimHint": "0 = 안 함; 비워 둠 = 모든 기기와 동일",
      "s.phones.pixelShift": "픽셀 이동",
      "s.phones.on": "켜기",
      "s.phones.off": "끄기"
    }
  },
  "id": {
    "strings": {
      "s.oled.perDeviceHint": "Setiap perangkat dapat menimpa pengaturan ini (Pengaturan › Perangkat).",
      "s.phones.idleDim": "Redup saat diam (menit)",
      "s.phones.idleDimHint": "0 = tidak pernah; kosong = sama seperti semua perangkat",
      "s.phones.pixelShift": "Geser piksel",
      "s.phones.on": "Aktif",
      "s.phones.off": "Nonaktif"
    }
  },
  "th": {
    "strings": {
      "s.oled.perDeviceHint": "แต่ละอุปกรณ์สามารถตั้งค่าแทนที่ได้ (การตั้งค่า › อุปกรณ์)",
      "s.phones.idleDim": "หรี่หน้าจอเมื่อไม่ใช้งาน (นาที)",
      "s.phones.idleDimHint": "0 = ไม่เคย; เว้นว่าง = เหมือนทุกอุปกรณ์",
      "s.phones.pixelShift": "เลื่อนพิกเซล",
      "s.phones.on": "เปิด",
      "s.phones.off": "ปิด"
    }
  },
  "uk": {
    "strings": {
      "s.oled.perDeviceHint": "Кожен пристрій може перевизначити ці параметри (Налаштування › Телефони).",
      "s.phones.idleDim": "Затемнення під час простою (хвилини)",
      "s.phones.idleDimHint": "0 = ніколи; порожньо = як на всіх пристроях",
      "s.phones.pixelShift": "Зсув пікселів",
      "s.phones.on": "Увімк.",
      "s.phones.off": "Вимк."
    }
  },
  "hi": {
    "strings": {
      "s.oled.perDeviceHint": "प्रत्येक डिवाइस इन्हें अलग से बदल सकता है (सेटिंग्स › डिवाइस)।",
      "s.phones.idleDim": "निष्क्रिय होने पर मंद करें (मिनट)",
      "s.phones.idleDimHint": "0 = कभी नहीं; खाली = सभी डिवाइस जैसा",
      "s.phones.pixelShift": "पिक्सेल शिफ्ट",
      "s.phones.on": "चालू",
      "s.phones.off": "बंद"
    }
  },
  "cs": {
    "strings": {
      "s.oled.perDeviceHint": "Každé zařízení může toto nastavení přepsat (Nastavení › Telefony).",
      "s.phones.idleDim": "Ztlumit při nečinnosti (minuty)",
      "s.phones.idleDimHint": "0 = nikdy; prázdné = stejně jako všechna zařízení",
      "s.phones.pixelShift": "Posun pixelů",
      "s.phones.on": "Zapnuto",
      "s.phones.off": "Vypnuto"
    }
  },
  "ar": {
    "strings": {
      "s.oled.perDeviceHint": "يمكن لكل جهاز تجاوز هذه الإعدادات (الإعدادات › الهواتف).",
      "s.phones.idleDim": "تعتيم عند الخمول (دقائق)",
      "s.phones.idleDimHint": "0 = أبدًا؛ فارغ = مثل جميع الأجهزة",
      "s.phones.pixelShift": "إزاحة البكسل",
      "s.phones.on": "تشغيل",
      "s.phones.off": "إيقاف"
    }
  },
  "zh-Hant": {
    "strings": {
      "s.oled.perDeviceHint": "每部裝置都可個別覆寫這兩項（設定 › 裝置）。",
      "s.phones.idleDim": "閒置自動調暗（分鐘）",
      "s.phones.idleDimHint": "0 = 從不；留空 = 與所有裝置相同",
      "s.phones.pixelShift": "像素防烙印位移",
      "s.phones.on": "開啟",
      "s.phones.off": "關閉"
    }
  }
}));
