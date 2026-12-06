// PhoneBox interface translations for the choice of tone of each sound (#1210, #1339). See docs/DEVELOPMENT.md for the locale checks.
// Loads after locale-zz-night.js and uses its deep merge, for the same reason (check-release.py parses the literal below).
window.PhoneBoxLocaleData = Object.assign(pbNightMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "s.display.tone": "Tone",
      "s.display.tone.beeps": "Two beeps",
      "s.display.tone.rising": "Rising",
      "s.display.tone.falling": "Falling",
      "s.display.tone.dingdong": "Ding-dong",
      "s.display.tone.bell": "Soft bell",
      "s.display.tone.play": "Play",
      "s.display.tone.upload": "Upload",
      "s.display.tone.clear": "Clear",
      "s.display.tone.custom": "Custom",
      "s.display.tone.uploaded": "Custom sound uploaded.",
      "s.display.tone.cleared": "Custom sound removed.",
      "s.display.tone.tooBig": "The sound must be 512 KB or smaller."
    }
  },
  "tr": {
    "strings": {
      "s.display.tone": "Ton",
      "s.display.tone.beeps": "İki bip",
      "s.display.tone.rising": "Yükselen",
      "s.display.tone.falling": "Alçalan",
      "s.display.tone.dingdong": "Ding-dong",
      "s.display.tone.bell": "Yumuşak zil",
      "s.display.tone.play": "Çal",
      "s.display.tone.upload": "Yükle",
      "s.display.tone.clear": "Temizle",
      "s.display.tone.custom": "Özel",
      "s.display.tone.uploaded": "Özel ses yüklendi.",
      "s.display.tone.cleared": "Özel ses kaldırıldı.",
      "s.display.tone.tooBig": "Ses dosyası en fazla 512 KB olabilir."
    }
  },
  "de": {
    "strings": {
      "s.display.tone": "Ton",
      "s.display.tone.beeps": "Zwei Pieptöne",
      "s.display.tone.rising": "Aufsteigend",
      "s.display.tone.falling": "Absteigend",
      "s.display.tone.dingdong": "Ding-Dong",
      "s.display.tone.bell": "Sanfte Glocke",
      "s.display.tone.play": "Abspielen",
      "s.display.tone.upload": "Hochladen",
      "s.display.tone.clear": "Entfernen",
      "s.display.tone.custom": "Benutzerdefiniert",
      "s.display.tone.uploaded": "Eigener Ton hochgeladen.",
      "s.display.tone.cleared": "Eigener Ton entfernt.",
      "s.display.tone.tooBig": "Der Ton darf höchstens 512 KB groß sein."
    }
  },
  "fr": {
    "strings": {
      "s.display.tone": "Tonalité",
      "s.display.tone.beeps": "Deux bips",
      "s.display.tone.rising": "Montante",
      "s.display.tone.falling": "Descendante",
      "s.display.tone.dingdong": "Ding-dong",
      "s.display.tone.bell": "Cloche douce",
      "s.display.tone.play": "Écouter",
      "s.display.tone.upload": "Importer",
      "s.display.tone.clear": "Effacer",
      "s.display.tone.custom": "Personnalisé",
      "s.display.tone.uploaded": "Son personnalisé importé.",
      "s.display.tone.cleared": "Son personnalisé supprimé.",
      "s.display.tone.tooBig": "Le fichier audio doit faire 512 Ko ou moins."
    }
  },
  "es": {
    "strings": {
      "s.display.tone": "Tono",
      "s.display.tone.beeps": "Dos pitidos",
      "s.display.tone.rising": "Ascendente",
      "s.display.tone.falling": "Descendente",
      "s.display.tone.dingdong": "Ding-dong",
      "s.display.tone.bell": "Campana suave",
      "s.display.tone.play": "Reproducir",
      "s.display.tone.upload": "Subir",
      "s.display.tone.clear": "Quitar",
      "s.display.tone.custom": "Personalizado",
      "s.display.tone.uploaded": "Sonido personalizado subido.",
      "s.display.tone.cleared": "Sonido personalizado eliminado.",
      "s.display.tone.tooBig": "El sonido debe pesar 512 KB o menos."
    }
  },
  "it": {
    "strings": {
      "s.display.tone": "Tono",
      "s.display.tone.beeps": "Due bip",
      "s.display.tone.rising": "Ascendente",
      "s.display.tone.falling": "Discendente",
      "s.display.tone.dingdong": "Din-don",
      "s.display.tone.bell": "Campana delicata",
      "s.display.tone.play": "Riproduci",
      "s.display.tone.upload": "Carica",
      "s.display.tone.clear": "Rimuovi",
      "s.display.tone.custom": "Personalizzato",
      "s.display.tone.uploaded": "Suono personalizzato caricato.",
      "s.display.tone.cleared": "Suono personalizzato rimosso.",
      "s.display.tone.tooBig": "Il file audio deve essere al massimo 512 KB."
    }
  },
  "pt": {
    "strings": {
      "s.display.tone": "Tom",
      "s.display.tone.beeps": "Dois bipes",
      "s.display.tone.rising": "Ascendente",
      "s.display.tone.falling": "Descendente",
      "s.display.tone.dingdong": "Ding-dong",
      "s.display.tone.bell": "Sino suave",
      "s.display.tone.play": "Reproduzir",
      "s.display.tone.upload": "Enviar",
      "s.display.tone.clear": "Limpar",
      "s.display.tone.custom": "Personalizado",
      "s.display.tone.uploaded": "Som personalizado enviado.",
      "s.display.tone.cleared": "Som personalizado removido.",
      "s.display.tone.tooBig": "O som deve ter 512 KB ou menos."
    }
  },
  "pt-BR": {
    "strings": {
      "s.display.tone": "Tom",
      "s.display.tone.beeps": "Dois bipes",
      "s.display.tone.rising": "Ascendente",
      "s.display.tone.falling": "Descendente",
      "s.display.tone.dingdong": "Ding-dong",
      "s.display.tone.bell": "Sino suave",
      "s.display.tone.play": "Reproduzir",
      "s.display.tone.upload": "Enviar",
      "s.display.tone.clear": "Limpar",
      "s.display.tone.custom": "Personalizado",
      "s.display.tone.uploaded": "Som personalizado enviado.",
      "s.display.tone.cleared": "Som personalizado removido.",
      "s.display.tone.tooBig": "O som deve ter 512 KB ou menos."
    }
  },
  "ro": {
    "strings": {
      "s.display.tone": "Ton",
      "s.display.tone.beeps": "Două bipuri",
      "s.display.tone.rising": "Ascendent",
      "s.display.tone.falling": "Descendent",
      "s.display.tone.dingdong": "Ding-dong",
      "s.display.tone.bell": "Clopoțel discret",
      "s.display.tone.play": "Redă",
      "s.display.tone.upload": "Încarcă",
      "s.display.tone.clear": "Șterge",
      "s.display.tone.custom": "Personalizat",
      "s.display.tone.uploaded": "Sunet personalizat încărcat.",
      "s.display.tone.cleared": "Sunet personalizat eliminat.",
      "s.display.tone.tooBig": "Sunetul trebuie să aibă cel mult 512 KB."
    }
  },
  "nl": {
    "strings": {
      "s.display.tone": "Toon",
      "s.display.tone.beeps": "Twee piepjes",
      "s.display.tone.rising": "Oplopend",
      "s.display.tone.falling": "Aflopend",
      "s.display.tone.dingdong": "Dingdong",
      "s.display.tone.bell": "Zachte bel",
      "s.display.tone.play": "Afspelen",
      "s.display.tone.upload": "Uploaden",
      "s.display.tone.clear": "Wissen",
      "s.display.tone.custom": "Aangepast",
      "s.display.tone.uploaded": "Aangepast geluid geüpload.",
      "s.display.tone.cleared": "Aangepast geluid verwijderd.",
      "s.display.tone.tooBig": "Het geluid mag maximaal 512 KB zijn."
    }
  },
  "pl": {
    "strings": {
      "s.display.tone": "Ton",
      "s.display.tone.beeps": "Dwa sygnały",
      "s.display.tone.rising": "Rosnący",
      "s.display.tone.falling": "Opadający",
      "s.display.tone.dingdong": "Ding-dong",
      "s.display.tone.bell": "Delikatny dzwonek",
      "s.display.tone.play": "Odtwórz",
      "s.display.tone.upload": "Prześlij",
      "s.display.tone.clear": "Wyczyść",
      "s.display.tone.custom": "Własny",
      "s.display.tone.uploaded": "Przesłano własny dźwięk.",
      "s.display.tone.cleared": "Usunięto własny dźwięk.",
      "s.display.tone.tooBig": "Dźwięk może mieć maksymalnie 512 KB."
    }
  },
  "ru": {
    "strings": {
      "s.display.tone": "Тон",
      "s.display.tone.beeps": "Два сигнала",
      "s.display.tone.rising": "Восходящий",
      "s.display.tone.falling": "Нисходящий",
      "s.display.tone.dingdong": "Динь-дон",
      "s.display.tone.bell": "Мягкий колокольчик",
      "s.display.tone.play": "Прослушать",
      "s.display.tone.upload": "Загрузить",
      "s.display.tone.clear": "Очистить",
      "s.display.tone.custom": "Свой",
      "s.display.tone.uploaded": "Свой звук загружен.",
      "s.display.tone.cleared": "Свой звук удалён.",
      "s.display.tone.tooBig": "Размер звука должен быть не более 512 КБ."
    }
  },
  "el": {
    "strings": {
      "s.display.tone": "Τόνος",
      "s.display.tone.beeps": "Δύο μπιπ",
      "s.display.tone.rising": "Ανοδικός",
      "s.display.tone.falling": "Καθοδικός",
      "s.display.tone.dingdong": "Ντιν-ντον",
      "s.display.tone.bell": "Απαλό καμπανάκι",
      "s.display.tone.play": "Αναπαραγωγή",
      "s.display.tone.upload": "Μεταφόρτωση",
      "s.display.tone.clear": "Αφαίρεση",
      "s.display.tone.custom": "Προσαρμοσμένος",
      "s.display.tone.uploaded": "Ο προσαρμοσμένος ήχος μεταφορτώθηκε.",
      "s.display.tone.cleared": "Ο προσαρμοσμένος ήχος αφαιρέθηκε.",
      "s.display.tone.tooBig": "Ο ήχος πρέπει να είναι 512 KB ή μικρότερος."
    }
  },
  "vi": {
    "strings": {
      "s.display.tone": "Âm báo",
      "s.display.tone.beeps": "Hai tiếng bíp",
      "s.display.tone.rising": "Tăng dần",
      "s.display.tone.falling": "Giảm dần",
      "s.display.tone.dingdong": "Đing-đoong",
      "s.display.tone.bell": "Chuông nhẹ",
      "s.display.tone.play": "Phát",
      "s.display.tone.upload": "Tải lên",
      "s.display.tone.clear": "Xóa",
      "s.display.tone.custom": "Tùy chỉnh",
      "s.display.tone.uploaded": "Đã tải âm thanh tùy chỉnh lên.",
      "s.display.tone.cleared": "Đã xóa âm thanh tùy chỉnh.",
      "s.display.tone.tooBig": "Âm thanh phải có dung lượng tối đa 512 KB."
    }
  },
  "zh": {
    "strings": {
      "s.display.tone": "提示音",
      "s.display.tone.beeps": "两声哔",
      "s.display.tone.rising": "上行音",
      "s.display.tone.falling": "下行音",
      "s.display.tone.dingdong": "叮咚",
      "s.display.tone.bell": "轻柔铃声",
      "s.display.tone.play": "播放",
      "s.display.tone.upload": "上传",
      "s.display.tone.clear": "清除",
      "s.display.tone.custom": "自定义",
      "s.display.tone.uploaded": "已上传自定义提示音。",
      "s.display.tone.cleared": "已移除自定义提示音。",
      "s.display.tone.tooBig": "音频文件大小不能超过 512 KB。"
    }
  },
  "ja": {
    "strings": {
      "s.display.tone": "トーン",
      "s.display.tone.beeps": "ビープ音 2 回",
      "s.display.tone.rising": "上昇音",
      "s.display.tone.falling": "下降音",
      "s.display.tone.dingdong": "ピンポン",
      "s.display.tone.bell": "やわらかいベル",
      "s.display.tone.play": "再生",
      "s.display.tone.upload": "アップロード",
      "s.display.tone.clear": "削除",
      "s.display.tone.custom": "カスタム",
      "s.display.tone.uploaded": "カスタム音をアップロードしました。",
      "s.display.tone.cleared": "カスタム音を削除しました。",
      "s.display.tone.tooBig": "音声ファイルは 512 KB 以下にしてください。"
    }
  },
  "ko": {
    "strings": {
      "s.display.tone": "톤",
      "s.display.tone.beeps": "삐 소리 두 번",
      "s.display.tone.rising": "상승음",
      "s.display.tone.falling": "하강음",
      "s.display.tone.dingdong": "딩동",
      "s.display.tone.bell": "부드러운 벨",
      "s.display.tone.play": "재생",
      "s.display.tone.upload": "업로드",
      "s.display.tone.clear": "지우기",
      "s.display.tone.custom": "사용자 지정",
      "s.display.tone.uploaded": "사용자 지정 사운드를 업로드했습니다.",
      "s.display.tone.cleared": "사용자 지정 사운드를 제거했습니다.",
      "s.display.tone.tooBig": "사운드 파일은 512 KB 이하이어야 합니다."
    }
  },
  "id": {
    "strings": {
      "s.display.tone": "Nada",
      "s.display.tone.beeps": "Dua bip",
      "s.display.tone.rising": "Naik",
      "s.display.tone.falling": "Turun",
      "s.display.tone.dingdong": "Ding-dong",
      "s.display.tone.bell": "Lonceng lembut",
      "s.display.tone.play": "Putar",
      "s.display.tone.upload": "Unggah",
      "s.display.tone.clear": "Hapus",
      "s.display.tone.custom": "Kustom",
      "s.display.tone.uploaded": "Suara kustom diunggah.",
      "s.display.tone.cleared": "Suara kustom dihapus.",
      "s.display.tone.tooBig": "Ukuran suara harus 512 KB atau lebih kecil."
    }
  },
  "th": {
    "strings": {
      "s.display.tone": "โทนเสียง",
      "s.display.tone.beeps": "บี๊บสองครั้ง",
      "s.display.tone.rising": "ไล่เสียงขึ้น",
      "s.display.tone.falling": "ไล่เสียงลง",
      "s.display.tone.dingdong": "ติ๊งต่อง",
      "s.display.tone.bell": "ระฆังนุ่ม",
      "s.display.tone.play": "เล่น",
      "s.display.tone.upload": "อัปโหลด",
      "s.display.tone.clear": "ล้าง",
      "s.display.tone.custom": "กำหนดเอง",
      "s.display.tone.uploaded": "อัปโหลดเสียงกำหนดเองแล้ว",
      "s.display.tone.cleared": "ลบเสียงกำหนดเองแล้ว",
      "s.display.tone.tooBig": "ไฟล์เสียงต้องมีขนาดไม่เกิน 512 KB"
    }
  },
  "uk": {
    "strings": {
      "s.display.tone": "Тон",
      "s.display.tone.beeps": "Два сигнали",
      "s.display.tone.rising": "Висхідний",
      "s.display.tone.falling": "Низхідний",
      "s.display.tone.dingdong": "Дінь-дон",
      "s.display.tone.bell": "М’який дзвіночок",
      "s.display.tone.play": "Прослухати",
      "s.display.tone.upload": "Вивантажити",
      "s.display.tone.clear": "Очистити",
      "s.display.tone.custom": "Власний",
      "s.display.tone.uploaded": "Власний звук вивантажено.",
      "s.display.tone.cleared": "Власний звук видалено.",
      "s.display.tone.tooBig": "Розмір звуку не має перевищувати 512 КБ."
    }
  },
  "hi": {
    "strings": {
      "s.display.tone": "टोन",
      "s.display.tone.beeps": "दो बीप",
      "s.display.tone.rising": "चढ़ती धुन",
      "s.display.tone.falling": "उतरती धुन",
      "s.display.tone.dingdong": "डिंग-डोंग",
      "s.display.tone.bell": "हल्की घंटी",
      "s.display.tone.play": "चलाएँ",
      "s.display.tone.upload": "अपलोड करें",
      "s.display.tone.clear": "हटाएँ",
      "s.display.tone.custom": "कस्टम",
      "s.display.tone.uploaded": "कस्टम ध्वनि अपलोड की गई.",
      "s.display.tone.cleared": "कस्टम ध्वनि हटाई गई.",
      "s.display.tone.tooBig": "ध्वनि फ़ाइल 512 KB या उससे छोटी होनी चाहिए."
    }
  },
  "cs": {
    "strings": {
      "s.display.tone": "Tón",
      "s.display.tone.beeps": "Dvě pípnutí",
      "s.display.tone.rising": "Stoupající",
      "s.display.tone.falling": "Klesající",
      "s.display.tone.dingdong": "Ding-dong",
      "s.display.tone.bell": "Jemný zvonek",
      "s.display.tone.play": "Přehrát",
      "s.display.tone.upload": "Nahrát",
      "s.display.tone.clear": "Vymazat",
      "s.display.tone.custom": "Vlastní",
      "s.display.tone.uploaded": "Vlastní zvuk byl nahrán.",
      "s.display.tone.cleared": "Vlastní zvuk byl odstraněn.",
      "s.display.tone.tooBig": "Zvuk musí mít nejvýše 512 KB."
    }
  },
  "ar": {
    "strings": {
      "s.display.tone": "النغمة",
      "s.display.tone.beeps": "صفيران",
      "s.display.tone.rising": "تصاعدية",
      "s.display.tone.falling": "تنازلية",
      "s.display.tone.dingdong": "دينغ دونغ",
      "s.display.tone.bell": "جرس هادئ",
      "s.display.tone.play": "تشغيل",
      "s.display.tone.upload": "رفع",
      "s.display.tone.clear": "مسح",
      "s.display.tone.custom": "مخصص",
      "s.display.tone.uploaded": "تم رفع الصوت المخصص.",
      "s.display.tone.cleared": "تمت إزالة الصوت المخصص.",
      "s.display.tone.tooBig": "يجب أن يكون حجم الصوت 512 كيلوبايت أو أقل."
    }
  },
  "zh-Hant": {
    "strings": {
      "s.display.tone": "提示音",
      "s.display.tone.beeps": "兩聲嗶",
      "s.display.tone.rising": "上行音",
      "s.display.tone.falling": "下行音",
      "s.display.tone.dingdong": "叮咚",
      "s.display.tone.bell": "輕柔鈴聲",
      "s.display.tone.play": "播放",
      "s.display.tone.upload": "上傳",
      "s.display.tone.clear": "清除",
      "s.display.tone.custom": "自訂",
      "s.display.tone.uploaded": "已上傳自訂提示音。",
      "s.display.tone.cleared": "已移除自訂提示音。",
      "s.display.tone.tooBig": "音訊檔案大小不可超過 512 KB。"
    }
  }
}));
