// PhoneBox interface translations for WorkBuddy on the AI sessions widget: the verdict dot (main.js lightOf) and the
// two lines a WorkBuddy row can carry — how far its task list has got, and what its last turn changed.
// See docs/DEVELOPMENT.md for the locale checks. Loaded before locale-zz-night.js, which must stay last.
//
// Keys are the English strings: the panel asks for a key and gets this language's text back, so every language must
// carry every key or the English one would show through in the middle of another language.
// Merged deeply, like locale-zz-night.js: a plain top-level assign replaces each language's whole entry, which would
// drop every panel string locale-existing.js filled in for that language.
function pbWorkBuddyMerge(prev, extra) {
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
window.PhoneBoxLocaleData = Object.assign(pbWorkBuddyMerge(window.PhoneBoxLocaleData || {}, {
  "tr": {
    "panel": {
      "All clear": "Her şey yolunda",
      "Work in progress": "Çalışma sürüyor",
      "Needs attention": "İlgi gerekiyor",
      "{done}/{total} steps": "{done}/{total} adım",
      "Steps": "Adımlar",
      "changed {n} files · +{add} −{del}": "{n} dosya değişti · +{add} −{del}",
      "{n} more files": "{n} dosya daha"
    }
  },
  "de": {
    "panel": {
      "All clear": "Alles in Ordnung",
      "Work in progress": "Arbeit läuft",
      "Needs attention": "Aufmerksamkeit nötig",
      "{done}/{total} steps": "{done}/{total} Schritte",
      "Steps": "Schritte",
      "changed {n} files · +{add} −{del}": "{n} Dateien geändert · +{add} −{del}",
      "{n} more files": "noch {n} Dateien"
    }
  },
  "fr": {
    "panel": {
      "All clear": "Tout va bien",
      "Work in progress": "Travail en cours",
      "Needs attention": "Attention requise",
      "{done}/{total} steps": "{done}/{total} étapes",
      "Steps": "Étapes",
      "changed {n} files · +{add} −{del}": "{n} fichiers modifiés · +{add} −{del}",
      "{n} more files": "{n} fichiers de plus"
    }
  },
  "es": {
    "panel": {
      "All clear": "Todo en orden",
      "Work in progress": "Trabajo en curso",
      "Needs attention": "Requiere atención",
      "{done}/{total} steps": "{done}/{total} pasos",
      "Steps": "Pasos",
      "changed {n} files · +{add} −{del}": "{n} archivos modificados · +{add} −{del}",
      "{n} more files": "{n} archivos más"
    }
  },
  "it": {
    "panel": {
      "All clear": "Tutto a posto",
      "Work in progress": "Lavoro in corso",
      "Needs attention": "Richiede attenzione",
      "{done}/{total} steps": "{done}/{total} passi",
      "Steps": "Passi",
      "changed {n} files · +{add} −{del}": "{n} file modificati · +{add} −{del}",
      "{n} more files": "altri {n} file"
    }
  },
  "pt": {
    "panel": {
      "All clear": "Tudo em ordem",
      "Work in progress": "Trabalho em curso",
      "Needs attention": "Requer atenção",
      "{done}/{total} steps": "{done}/{total} passos",
      "Steps": "Passos",
      "changed {n} files · +{add} −{del}": "{n} ficheiros alterados · +{add} −{del}",
      "{n} more files": "mais {n} ficheiros"
    }
  },
  "pt-BR": {
    "panel": {
      "All clear": "Tudo certo",
      "Work in progress": "Trabalho em andamento",
      "Needs attention": "Precisa de atenção",
      "{done}/{total} steps": "{done}/{total} etapas",
      "Steps": "Etapas",
      "changed {n} files · +{add} −{del}": "{n} arquivos alterados · +{add} −{del}",
      "{n} more files": "mais {n} arquivos"
    }
  },
  "ro": {
    "panel": {
      "All clear": "Totul e în regulă",
      "Work in progress": "Se lucrează",
      "Needs attention": "Necesită atenție",
      "{done}/{total} steps": "{done}/{total} pași",
      "Steps": "Pași",
      "changed {n} files · +{add} −{del}": "{n} fișiere modificate · +{add} −{del}",
      "{n} more files": "încă {n} fișiere"
    }
  },
  "nl": {
    "panel": {
      "All clear": "Alles in orde",
      "Work in progress": "Werk loopt",
      "Needs attention": "Aandacht nodig",
      "{done}/{total} steps": "{done}/{total} stappen",
      "Steps": "Stappen",
      "changed {n} files · +{add} −{del}": "{n} bestanden gewijzigd · +{add} −{del}",
      "{n} more files": "nog {n} bestanden"
    }
  },
  "pl": {
    "panel": {
      "All clear": "Wszystko w porządku",
      "Work in progress": "Praca trwa",
      "Needs attention": "Wymaga uwagi",
      "{done}/{total} steps": "{done}/{total} kroków",
      "Steps": "Kroki",
      "changed {n} files · +{add} −{del}": "{n} plików zmieniono · +{add} −{del}",
      "{n} more files": "jeszcze {n} plików"
    }
  },
  "ru": {
    "panel": {
      "All clear": "Всё в порядке",
      "Work in progress": "Работа идёт",
      "Needs attention": "Требует внимания",
      "{done}/{total} steps": "{done}/{total} шагов",
      "Steps": "Шаги",
      "changed {n} files · +{add} −{del}": "изменено файлов: {n} · +{add} −{del}",
      "{n} more files": "ещё файлов: {n}"
    }
  },
  "el": {
    "panel": {
      "All clear": "Όλα εντάξει",
      "Work in progress": "Εργασία σε εξέλιξη",
      "Needs attention": "Χρειάζεται προσοχή",
      "{done}/{total} steps": "{done}/{total} βήματα",
      "Steps": "Βήματα",
      "changed {n} files · +{add} −{del}": "{n} αρχεία άλλαξαν · +{add} −{del}",
      "{n} more files": "ακόμη {n} αρχεία"
    }
  },
  "vi": {
    "panel": {
      "All clear": "Mọi thứ ổn",
      "Work in progress": "Đang làm việc",
      "Needs attention": "Cần chú ý",
      "{done}/{total} steps": "{done}/{total} bước",
      "Steps": "Các bước",
      "changed {n} files · +{add} −{del}": "{n} tệp đã đổi · +{add} −{del}",
      "{n} more files": "thêm {n} tệp"
    }
  },
  "zh": {
    "panel": {
      "All clear": "一切正常",
      "Work in progress": "正在处理",
      "Needs attention": "需要关注",
      "{done}/{total} steps": "{done}/{total} 步",
      "Steps": "步骤",
      "changed {n} files · +{add} −{del}": "改动 {n} 个文件 · +{add} −{del}",
      "{n} more files": "还有 {n} 个文件"
    }
  },
  "ja": {
    "panel": {
      "All clear": "すべて正常",
      "Work in progress": "作業中",
      "Needs attention": "要注意",
      "{done}/{total} steps": "{done}/{total} ステップ",
      "Steps": "ステップ",
      "changed {n} files · +{add} −{del}": "{n} ファイル変更 · +{add} −{del}",
      "{n} more files": "他 {n} ファイル"
    }
  },
  "ko": {
    "panel": {
      "All clear": "모두 정상",
      "Work in progress": "작업 중",
      "Needs attention": "확인 필요",
      "{done}/{total} steps": "{done}/{total} 단계",
      "Steps": "단계",
      "changed {n} files · +{add} −{del}": "파일 {n}개 변경 · +{add} −{del}",
      "{n} more files": "파일 {n}개 더"
    }
  },
  "id": {
    "panel": {
      "All clear": "Semua beres",
      "Work in progress": "Sedang bekerja",
      "Needs attention": "Perlu perhatian",
      "{done}/{total} steps": "{done}/{total} langkah",
      "Steps": "Langkah",
      "changed {n} files · +{add} −{del}": "{n} berkas diubah · +{add} −{del}",
      "{n} more files": "{n} berkas lagi"
    }
  },
  "th": {
    "panel": {
      "All clear": "ปกติดี",
      "Work in progress": "กำลังทำงาน",
      "Needs attention": "ต้องดูแล",
      "{done}/{total} steps": "{done}/{total} ขั้นตอน",
      "Steps": "ขั้นตอน",
      "changed {n} files · +{add} −{del}": "เปลี่ยน {n} ไฟล์ · +{add} −{del}",
      "{n} more files": "อีก {n} ไฟล์"
    }
  },
  "uk": {
    "panel": {
      "All clear": "Усе гаразд",
      "Work in progress": "Робота триває",
      "Needs attention": "Потребує уваги",
      "{done}/{total} steps": "{done}/{total} кроків",
      "Steps": "Кроки",
      "changed {n} files · +{add} −{del}": "змінено файлів: {n} · +{add} −{del}",
      "{n} more files": "ще файлів: {n}"
    }
  },
  "hi": {
    "panel": {
      "All clear": "सब ठीक है",
      "Work in progress": "काम चल रहा है",
      "Needs attention": "ध्यान चाहिए",
      "{done}/{total} steps": "{done}/{total} चरण",
      "Steps": "चरण",
      "changed {n} files · +{add} −{del}": "{n} फ़ाइलें बदलीं · +{add} −{del}",
      "{n} more files": "{n} और फ़ाइलें"
    }
  },
  "cs": {
    "panel": {
      "All clear": "Vše v pořádku",
      "Work in progress": "Práce běží",
      "Needs attention": "Vyžaduje pozornost",
      "{done}/{total} steps": "{done}/{total} kroků",
      "Steps": "Kroky",
      "changed {n} files · +{add} −{del}": "změněno souborů: {n} · +{add} −{del}",
      "{n} more files": "ještě {n} souborů"
    }
  },
  "ar": {
    "panel": {
      "All clear": "كل شيء على ما يرام",
      "Work in progress": "العمل جارٍ",
      "Needs attention": "يحتاج انتباهًا",
      "{done}/{total} steps": "{done}/{total} خطوات",
      "Steps": "الخطوات",
      "changed {n} files · +{add} −{del}": "تم تغيير {n} ملفات · +{add} −{del}",
      "{n} more files": "{n} ملفات أخرى"
    }
  },
  "zh-Hant": {
    "panel": {
      "All clear": "一切正常",
      "Work in progress": "正在處理",
      "Needs attention": "需要關注",
      "{done}/{total} steps": "{done}/{total} 步",
      "Steps": "步驟",
      "changed {n} files · +{add} −{del}": "改動 {n} 個檔案 · +{add} −{del}",
      "{n} more files": "還有 {n} 個檔案"
    }
  }
}));
