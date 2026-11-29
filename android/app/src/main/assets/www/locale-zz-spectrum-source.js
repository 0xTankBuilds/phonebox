// PhoneBox interface translations for the Spectrum bars Sound option. See docs/DEVELOPMENT.md for the locale checks.
// Merged deeply into the other packs: a plain top-level assign would replace whole language entries, and this file
// loads last among the locale-*.js files.
function pbSpectrumSourceMerge(prev, extra) {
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
window.PhoneBoxLocaleData = Object.assign(pbSpectrumSourceMerge(window.PhoneBoxLocaleData || {}, {
  "tr": {
    "catalog": {
      "Sound": "Ses",
      "Everything the computer plays": "Bilgisayarın çaldığı her şey",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Yalnızca Şimdi çalıyor'daki uygulama (Windows: Discord, oyunlar ve sistem sesleri değil)"
    }
  },
  "de": {
    "catalog": {
      "Sound": "Ton",
      "Everything the computer plays": "Alles, was der Computer abspielt",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Nur die App in „Wird abgespielt“ (Windows: nicht Discord, Spiele oder Systemklänge)"
    }
  },
  "fr": {
    "catalog": {
      "Sound": "Son",
      "Everything the computer plays": "Tout ce que l’ordinateur joue",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Seulement l’app de En cours de lecture (Windows : ni Discord, ni les jeux, ni les sons système)"
    }
  },
  "es": {
    "catalog": {
      "Sound": "Sonido",
      "Everything the computer plays": "Todo lo que reproduce el ordenador",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Solo la app de Reproduciendo (Windows: ni Discord, ni juegos, ni sonidos del sistema)"
    }
  },
  "it": {
    "catalog": {
      "Sound": "Audio",
      "Everything the computer plays": "Tutto ciò che il computer riproduce",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Solo l’app in In riproduzione (Windows: non Discord, giochi o suoni di sistema)"
    }
  },
  "pt": {
    "catalog": {
      "Sound": "Som",
      "Everything the computer plays": "Tudo o que o computador reproduz",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Só a app de A reproduzir (Windows: não o Discord, jogos ou sons do sistema)"
    }
  },
  "pt-BR": {
    "catalog": {
      "Sound": "Som",
      "Everything the computer plays": "Tudo o que o computador toca",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Só o app de Tocando agora (Windows: não o Discord, jogos ou sons do sistema)"
    }
  },
  "ro": {
    "catalog": {
      "Sound": "Sunet",
      "Everything the computer plays": "Tot ce redă calculatorul",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Doar aplicația din Se redă acum (Windows: nu Discord, jocuri sau sunete de sistem)"
    }
  },
  "nl": {
    "catalog": {
      "Sound": "Geluid",
      "Everything the computer plays": "Alles wat de computer afspeelt",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Alleen de app in Wordt afgespeeld (Windows: niet Discord, games of systeemgeluiden)"
    }
  },
  "pl": {
    "catalog": {
      "Sound": "Dźwięk",
      "Everything the computer plays": "Wszystko, co odtwarza komputer",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Tylko aplikacja z Teraz odtwarzane (Windows: bez Discorda, gier i dźwięków systemowych)"
    }
  },
  "ru": {
    "catalog": {
      "Sound": "Звук",
      "Everything the computer plays": "Всё, что играет компьютер",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Только приложение из «Сейчас играет» (Windows: без Discord, игр и системных звуков)"
    }
  },
  "el": {
    "catalog": {
      "Sound": "Ήχος",
      "Everything the computer plays": "Ό,τι παίζει ο υπολογιστής",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Μόνο η εφαρμογή στο «Παίζει τώρα» (Windows: όχι Discord, παιχνίδια ή ήχοι συστήματος)"
    }
  },
  "vi": {
    "catalog": {
      "Sound": "Âm thanh",
      "Everything the computer plays": "Mọi thứ máy tính phát",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Chỉ ứng dụng trong Đang phát (Windows: không gồm Discord, trò chơi hay âm thanh hệ thống)"
    }
  },
  "zh": {
    "catalog": {
      "Sound": "声音",
      "Everything the computer plays": "电脑播放的所有声音",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "仅“正在播放”中的应用（Windows：不含 Discord、游戏或系统声音）"
    }
  },
  "ja": {
    "catalog": {
      "Sound": "サウンド",
      "Everything the computer plays": "コンピューターで再生されるすべての音",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "「再生中」のアプリのみ（Windows：Discord、ゲーム、システム音は除く）"
    }
  },
  "ko": {
    "catalog": {
      "Sound": "소리",
      "Everything the computer plays": "컴퓨터에서 재생되는 모든 소리",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "지금 재생 중인 앱만(Windows: Discord, 게임, 시스템 소리 제외)"
    }
  },
  "id": {
    "catalog": {
      "Sound": "Suara",
      "Everything the computer plays": "Semua yang diputar komputer",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Hanya aplikasi di Sedang diputar (Windows: bukan Discord, game, atau suara sistem)"
    }
  },
  "th": {
    "catalog": {
      "Sound": "เสียง",
      "Everything the computer plays": "ทุกอย่างที่คอมพิวเตอร์เล่น",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "เฉพาะแอปใน กำลังเล่น (Windows: ไม่รวม Discord เกม หรือเสียงระบบ)"
    }
  },
  "uk": {
    "catalog": {
      "Sound": "Звук",
      "Everything the computer plays": "Усе, що відтворює комп’ютер",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Лише застосунок із «Зараз грає» (Windows: без Discord, ігор і системних звуків)"
    }
  },
  "hi": {
    "catalog": {
      "Sound": "आवाज़",
      "Everything the computer plays": "कंप्यूटर जो कुछ भी चलाता है",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "सिर्फ़ अभी चल रहा वाला ऐप (Windows: Discord, गेम या सिस्टम आवाज़ें नहीं)"
    }
  },
  "cs": {
    "catalog": {
      "Sound": "Zvuk",
      "Everything the computer plays": "Vše, co počítač přehrává",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "Jen aplikace v Právě hraje (Windows: ne Discord, hry ani systémové zvuky)"
    }
  },
  "ar": {
    "catalog": {
      "Sound": "الصوت",
      "Everything the computer plays": "كل ما يشغّله الكمبيوتر",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "التطبيق في قيد التشغيل فقط (Windows: ليس Discord أو الألعاب أو أصوات النظام)"
    }
  },
  "zh-Hant": {
    "catalog": {
      "Sound": "聲音",
      "Everything the computer plays": "電腦播放的所有聲音",
      "Only the app in Now playing (Windows: not Discord, games or system sounds)": "僅「正在播放」中的應用程式（Windows：不含 Discord、遊戲或系統音效）"
    }
  }
}));
