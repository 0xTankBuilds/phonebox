// PhoneBox interface translations for WorkBuddy on the AI sessions widget: the verdict dot (main.js lightOf) and the
// two lines a WorkBuddy row can carry — how far its task list has got, and what its last turn changed.
// Also the settings page's Allow always switch and its list of remembered workspaces and tools (Forget, Forget all).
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
  "en": {
    "strings": {
      "s.workbuddy.alwaysAllow": "Offer Always allow on the phone for requests that only read files on this computer (reading, listing and searching them). The workspace and tool are remembered on this computer, and later requests that match are allowed without a card.",
      "s.workbuddy.alwaysList": "Allowed always (workspace and tool)",
      "s.workbuddy.alwaysNone": "Nothing is remembered.",
      "s.workbuddy.alwaysForget": "Forget",
      "s.workbuddy.alwaysForgetAll": "Forget all",
      "s.workbuddy.alwaysError": "Could not read or change the list of what is allowed always"
    }
  },
  "tr": {
    "panel": {
      "All clear": "Her şey yolunda",
      "Work in progress": "Çalışma sürüyor",
      "Needs attention": "Dikkat gerektiriyor",
      "{done}/{total} steps": "{done}/{total} adım",
      "Steps": "Adımlar",
      "changed {n} files · +{add} −{del}": "{n} dosya değişti · +{add} −{del}",
      "{n} more files": "{n} dosya daha",
      "WorkBuddy usage": "WorkBuddy kullanımı",
      "This month": "Bu ay",
      "Busiest models, all time": "En çok kullanılan modeller, tüm zamanlar",
      "{n} tokens": "{n} token",
      "{n} credits": "{n} kredi",
      "{n} calls": "{n} çağrı"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Yalnızca bu bilgisayardaki dosyaları okuyan istekler için (okuma, listeleme ve arama) telefonda Her zaman izin ver seçeneğini sun. Çalışma alanı ve araç bu bilgisayarda hatırlanır; eşleşen sonraki istekler kart gösterilmeden onaylanır.",
      "s.workbuddy.alwaysList": "Her zaman izin verilenler (çalışma alanı ve araç)",
      "s.workbuddy.alwaysNone": "Hatırlanan bir şey yok.",
      "s.workbuddy.alwaysForget": "Unut",
      "s.workbuddy.alwaysForgetAll": "Tümünü unut",
      "s.workbuddy.alwaysError": "Her zaman izin verilenler listesi okunamadı veya değiştirilemedi"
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
      "{n} more files": "noch {n} Dateien",
      "WorkBuddy usage": "WorkBuddy-Nutzung",
      "This month": "Diesen Monat",
      "Busiest models, all time": "Meistgenutzte Modelle, gesamt",
      "{n} tokens": "{n} Tokens",
      "{n} credits": "{n} Credits",
      "{n} calls": "{n} Aufrufe"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "„Immer erlauben“ auf dem Telefon für Anfragen anbieten, die nur Dateien auf diesem Computer lesen (lesen, auflisten und durchsuchen). Arbeitsbereich und Werkzeug werden auf diesem Computer gemerkt, und spätere passende Anfragen werden ohne Karte erlaubt.",
      "s.workbuddy.alwaysList": "Immer erlaubt (Arbeitsbereich und Werkzeug)",
      "s.workbuddy.alwaysNone": "Nichts gemerkt.",
      "s.workbuddy.alwaysForget": "Vergessen",
      "s.workbuddy.alwaysForgetAll": "Alle vergessen",
      "s.workbuddy.alwaysError": "Die Liste der immer erlaubten Anfragen konnte nicht gelesen oder geändert werden"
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
      "{n} more files": "{n} fichiers de plus",
      "WorkBuddy usage": "Utilisation de WorkBuddy",
      "This month": "Ce mois-ci",
      "Busiest models, all time": "Modèles les plus utilisés, depuis le début",
      "{n} tokens": "{n} jetons",
      "{n} credits": "{n} crédits",
      "{n} calls": "{n} appels"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Proposer « Toujours autoriser » sur le téléphone pour les requêtes qui ne font que lire des fichiers de cet ordinateur (les lire, les lister, y chercher). L'espace de travail et l'outil sont mémorisés sur cet ordinateur, et les requêtes suivantes qui correspondent sont autorisées sans carte.",
      "s.workbuddy.alwaysList": "Toujours autorisés (espace de travail et outil)",
      "s.workbuddy.alwaysNone": "Rien n'est mémorisé.",
      "s.workbuddy.alwaysForget": "Oublier",
      "s.workbuddy.alwaysForgetAll": "Tout oublier",
      "s.workbuddy.alwaysError": "Impossible de lire ou de modifier la liste des autorisations permanentes"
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
      "{n} more files": "{n} archivos más",
      "WorkBuddy usage": "Uso de WorkBuddy",
      "This month": "Este mes",
      "Busiest models, all time": "Modelos más usados, desde siempre",
      "{n} tokens": "{n} tokens",
      "{n} credits": "{n} créditos",
      "{n} calls": "{n} llamadas"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Ofrecer «Permitir siempre» en el teléfono para las solicitudes que solo leen archivos de este ordenador (leerlos, listarlos y buscar en ellos). El espacio de trabajo y la herramienta se recuerdan en este ordenador, y las solicitudes posteriores que coincidan se permiten sin tarjeta.",
      "s.workbuddy.alwaysList": "Permitidos siempre (espacio de trabajo y herramienta)",
      "s.workbuddy.alwaysNone": "No hay nada recordado.",
      "s.workbuddy.alwaysForget": "Olvidar",
      "s.workbuddy.alwaysForgetAll": "Olvidar todo",
      "s.workbuddy.alwaysError": "No se pudo leer ni cambiar la lista de lo permitido siempre"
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
      "{n} more files": "altri {n} file",
      "WorkBuddy usage": "Utilizzo di WorkBuddy",
      "This month": "Questo mese",
      "Busiest models, all time": "Modelli più usati, da sempre",
      "{n} tokens": "{n} token",
      "{n} credits": "{n} crediti",
      "{n} calls": "{n} chiamate"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Offri «Consenti sempre» sul telefono per le richieste che leggono solo file di questo computer (leggerli, elencarli e cercarvi). Lo spazio di lavoro e lo strumento vengono ricordati su questo computer, e le richieste successive che corrispondono sono consentite senza scheda.",
      "s.workbuddy.alwaysList": "Consentiti sempre (spazio di lavoro e strumento)",
      "s.workbuddy.alwaysNone": "Nulla è memorizzato.",
      "s.workbuddy.alwaysForget": "Dimentica",
      "s.workbuddy.alwaysForgetAll": "Dimentica tutto",
      "s.workbuddy.alwaysError": "Impossibile leggere o modificare l'elenco di ciò che è consentito sempre"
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
      "{n} more files": "mais {n} ficheiros",
      "WorkBuddy usage": "Utilização do WorkBuddy",
      "This month": "Este mês",
      "Busiest models, all time": "Modelos mais usados, desde sempre",
      "{n} tokens": "{n} tokens",
      "{n} credits": "{n} créditos",
      "{n} calls": "{n} chamadas"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Oferecer «Permitir sempre» no telemóvel para pedidos que só leem ficheiros deste computador (ler, listar e procurar). A área de trabalho e a ferramenta ficam memorizadas neste computador, e os pedidos seguintes que correspondam são permitidos sem cartão.",
      "s.workbuddy.alwaysList": "Permitidos sempre (área de trabalho e ferramenta)",
      "s.workbuddy.alwaysNone": "Nada memorizado.",
      "s.workbuddy.alwaysForget": "Esquecer",
      "s.workbuddy.alwaysForgetAll": "Esquecer tudo",
      "s.workbuddy.alwaysError": "Não foi possível ler ou alterar a lista do que é permitido sempre"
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
      "{n} more files": "mais {n} arquivos",
      "WorkBuddy usage": "Uso do WorkBuddy",
      "This month": "Este mês",
      "Busiest models, all time": "Modelos mais usados, desde sempre",
      "{n} tokens": "{n} tokens",
      "{n} credits": "{n} créditos",
      "{n} calls": "{n} chamadas"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Oferecer \"Permitir sempre\" no celular para pedidos que só leem arquivos deste computador (ler, listar e pesquisar). O espaço de trabalho e a ferramenta ficam lembrados neste computador, e os pedidos seguintes que correspondam são permitidos sem cartão.",
      "s.workbuddy.alwaysList": "Permitidos sempre (espaço de trabalho e ferramenta)",
      "s.workbuddy.alwaysNone": "Nada lembrado.",
      "s.workbuddy.alwaysForget": "Esquecer",
      "s.workbuddy.alwaysForgetAll": "Esquecer tudo",
      "s.workbuddy.alwaysError": "Não foi possível ler ou alterar a lista do que é permitido sempre"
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
      "{n} more files": "încă {n} fișiere",
      "WorkBuddy usage": "Utilizare WorkBuddy",
      "This month": "Luna aceasta",
      "Busiest models, all time": "Modelele cele mai folosite, din totdeauna",
      "{n} tokens": "{n} tokeni",
      "{n} credits": "{n} credite",
      "{n} calls": "{n} apeluri"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Oferă „Permite mereu” pe telefon pentru cererile care doar citesc fișiere de pe acest computer (citire, listare și căutare). Spațiul de lucru și instrumentul sunt reținute pe acest computer, iar cererile următoare care se potrivesc sunt permise fără card.",
      "s.workbuddy.alwaysList": "Permise mereu (spațiu de lucru și instrument)",
      "s.workbuddy.alwaysNone": "Nu este reținut nimic.",
      "s.workbuddy.alwaysForget": "Uită",
      "s.workbuddy.alwaysForgetAll": "Uită tot",
      "s.workbuddy.alwaysError": "Lista celor permise mereu nu a putut fi citită sau modificată"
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
      "{n} more files": "nog {n} bestanden",
      "WorkBuddy usage": "WorkBuddy-gebruik",
      "This month": "Deze maand",
      "Busiest models, all time": "Meest gebruikte modellen, altijd",
      "{n} tokens": "{n} tokens",
      "{n} credits": "{n} credits",
      "{n} calls": "{n} aanroepen"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "\"Altijd toestaan\" op de telefoon aanbieden voor verzoeken die alleen bestanden op deze computer lezen (lezen, opsommen en doorzoeken). De werkruimte en het hulpmiddel worden op deze computer onthouden, en latere verzoeken die overeenkomen worden zonder kaart toegestaan.",
      "s.workbuddy.alwaysList": "Altijd toegestaan (werkruimte en hulpmiddel)",
      "s.workbuddy.alwaysNone": "Er is niets onthouden.",
      "s.workbuddy.alwaysForget": "Vergeten",
      "s.workbuddy.alwaysForgetAll": "Alles vergeten",
      "s.workbuddy.alwaysError": "De lijst van wat altijd is toegestaan kon niet worden gelezen of gewijzigd"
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
      "{n} more files": "jeszcze {n} plików",
      "WorkBuddy usage": "Użycie WorkBuddy",
      "This month": "W tym miesiącu",
      "Busiest models, all time": "Najczęściej używane modele, od początku",
      "{n} tokens": "tokeny: {n}",
      "{n} credits": "kredyty: {n}",
      "{n} calls": "wywołania: {n}"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Oferuj „Zawsze zezwalaj” na telefonie dla żądań, które tylko czytają pliki na tym komputerze (czytanie, wyświetlanie listy i przeszukiwanie). Obszar roboczy i narzędzie są zapamiętywane na tym komputerze, a kolejne pasujące żądania są dozwolone bez karty.",
      "s.workbuddy.alwaysList": "Zawsze dozwolone (obszar roboczy i narzędzie)",
      "s.workbuddy.alwaysNone": "Nic nie jest zapamiętane.",
      "s.workbuddy.alwaysForget": "Zapomnij",
      "s.workbuddy.alwaysForgetAll": "Zapomnij wszystko",
      "s.workbuddy.alwaysError": "Nie udało się odczytać ani zmienić listy tego, co jest zawsze dozwolone"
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
      "{n} more files": "ещё файлов: {n}",
      "WorkBuddy usage": "Использование WorkBuddy",
      "This month": "В этом месяце",
      "Busiest models, all time": "Самые используемые модели, за всё время",
      "{n} tokens": "токенов: {n}",
      "{n} credits": "кредитов: {n}",
      "{n} calls": "вызовов: {n}"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Предлагать «Разрешить всегда» на телефоне для запросов, которые только читают файлы на этом компьютере (чтение, просмотр списка и поиск). Рабочая область и инструмент запоминаются на этом компьютере, и последующие совпадающие запросы разрешаются без карточки.",
      "s.workbuddy.alwaysList": "Разрешено всегда (рабочая область и инструмент)",
      "s.workbuddy.alwaysNone": "Ничего не запомнено.",
      "s.workbuddy.alwaysForget": "Забыть",
      "s.workbuddy.alwaysForgetAll": "Забыть всё",
      "s.workbuddy.alwaysError": "Не удалось прочитать или изменить список того, что разрешено всегда"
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
      "{n} more files": "ακόμη {n} αρχεία",
      "WorkBuddy usage": "Χρήση WorkBuddy",
      "This month": "Αυτόν τον μήνα",
      "Busiest models, all time": "Πιο χρησιμοποιούμενα μοντέλα, συνολικά",
      "{n} tokens": "{n} token",
      "{n} credits": "{n} πιστώσεις",
      "{n} calls": "{n} κλήσεις"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Να προσφέρεται το «Να επιτρέπεται πάντα» στο τηλέφωνο για αιτήματα που μόνο διαβάζουν αρχεία αυτού του υπολογιστή (ανάγνωση, λίστα και αναζήτηση). Ο χώρος εργασίας και το εργαλείο απομνημονεύονται σε αυτόν τον υπολογιστή, και τα επόμενα αιτήματα που ταιριάζουν επιτρέπονται χωρίς κάρτα.",
      "s.workbuddy.alwaysList": "Επιτρέπονται πάντα (χώρος εργασίας και εργαλείο)",
      "s.workbuddy.alwaysNone": "Δεν έχει απομνημονευτεί τίποτα.",
      "s.workbuddy.alwaysForget": "Διαγραφή",
      "s.workbuddy.alwaysForgetAll": "Διαγραφή όλων",
      "s.workbuddy.alwaysError": "Δεν ήταν δυνατή η ανάγνωση ή η αλλαγή της λίστας όσων επιτρέπονται πάντα"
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
      "{n} more files": "thêm {n} tệp",
      "WorkBuddy usage": "Mức dùng WorkBuddy",
      "This month": "Tháng này",
      "Busiest models, all time": "Mô hình dùng nhiều nhất, từ trước đến nay",
      "{n} tokens": "{n} token",
      "{n} credits": "{n} tín dụng",
      "{n} calls": "{n} lượt gọi"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Cho phép chọn \"Luôn cho phép\" trên điện thoại với các yêu cầu chỉ đọc tệp trên máy tính này (đọc, liệt kê và tìm kiếm tệp). Không gian làm việc và công cụ được ghi nhớ trên máy tính này, và các yêu cầu khớp về sau được cho phép mà không cần thẻ.",
      "s.workbuddy.alwaysList": "Luôn cho phép (không gian làm việc và công cụ)",
      "s.workbuddy.alwaysNone": "Chưa ghi nhớ mục nào.",
      "s.workbuddy.alwaysForget": "Quên",
      "s.workbuddy.alwaysForgetAll": "Quên tất cả",
      "s.workbuddy.alwaysError": "Không đọc hoặc thay đổi được danh sách những mục luôn cho phép"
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
      "{n} more files": "还有 {n} 个文件",
      "WorkBuddy usage": "WorkBuddy 用量",
      "This month": "本月",
      "Busiest models, all time": "最常用的模型（全部时间）",
      "{n} tokens": "{n} token",
      "{n} credits": "{n} 额度",
      "{n} calls": "{n} 次调用"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "对只读取这台电脑上文件的请求（读取、列出和搜索文件）在手机上提供“始终允许”。工作区和工具会记在这台电脑上，之后匹配的请求无需卡片直接允许。",
      "s.workbuddy.alwaysList": "始终允许（工作区和工具）",
      "s.workbuddy.alwaysNone": "没有记住任何内容。",
      "s.workbuddy.alwaysForget": "忘记",
      "s.workbuddy.alwaysForgetAll": "全部忘记",
      "s.workbuddy.alwaysError": "无法读取或更改始终允许的列表"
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
      "{n} more files": "他 {n} ファイル",
      "WorkBuddy usage": "WorkBuddy の使用量",
      "This month": "今月",
      "Busiest models, all time": "よく使うモデル（全期間）",
      "{n} tokens": "{n} トークン",
      "{n} credits": "{n} クレジット",
      "{n} calls": "{n} 回の呼び出し"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "このコンピューターのファイルを読み取るだけのリクエスト（読み取り、一覧表示、検索）に、電話で「常に許可」を表示します。ワークスペースとツールはこのコンピューターに記録され、一致する以降のリクエストはカードなしで許可されます。",
      "s.workbuddy.alwaysList": "常に許可（ワークスペースとツール）",
      "s.workbuddy.alwaysNone": "記録されているものはありません。",
      "s.workbuddy.alwaysForget": "削除",
      "s.workbuddy.alwaysForgetAll": "すべて削除",
      "s.workbuddy.alwaysError": "常に許可の一覧を読み取りまたは変更できませんでした"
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
      "{n} more files": "파일 {n}개 더",
      "WorkBuddy usage": "WorkBuddy 사용량",
      "This month": "이번 달",
      "Busiest models, all time": "가장 많이 쓴 모델 (전체 기간)",
      "{n} tokens": "토큰 {n}",
      "{n} credits": "크레딧 {n}",
      "{n} calls": "호출 {n}회"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "이 컴퓨터의 파일을 읽기만 하는 요청(읽기, 목록 보기, 검색)에 대해 휴대폰에 \"항상 허용\"을 표시합니다. 작업 공간과 도구는 이 컴퓨터에 기억되며, 이후 일치하는 요청은 카드 없이 허용됩니다.",
      "s.workbuddy.alwaysList": "항상 허용됨(작업 공간과 도구)",
      "s.workbuddy.alwaysNone": "기억된 항목이 없습니다.",
      "s.workbuddy.alwaysForget": "삭제",
      "s.workbuddy.alwaysForgetAll": "모두 삭제",
      "s.workbuddy.alwaysError": "항상 허용 목록을 읽거나 변경할 수 없습니다"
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
      "{n} more files": "{n} berkas lagi",
      "WorkBuddy usage": "Penggunaan WorkBuddy",
      "This month": "Bulan ini",
      "Busiest models, all time": "Model paling sering dipakai, sepanjang waktu",
      "{n} tokens": "{n} token",
      "{n} credits": "{n} kredit",
      "{n} calls": "{n} panggilan"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Tawarkan \"Selalu izinkan\" di ponsel untuk permintaan yang hanya membaca berkas di komputer ini (membaca, mendaftar, dan mencari berkas). Ruang kerja dan alatnya diingat di komputer ini, dan permintaan berikutnya yang cocok diizinkan tanpa kartu.",
      "s.workbuddy.alwaysList": "Selalu diizinkan (ruang kerja dan alat)",
      "s.workbuddy.alwaysNone": "Belum ada yang diingat.",
      "s.workbuddy.alwaysForget": "Lupakan",
      "s.workbuddy.alwaysForgetAll": "Lupakan semua",
      "s.workbuddy.alwaysError": "Tidak dapat membaca atau mengubah daftar yang selalu diizinkan"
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
      "{n} more files": "อีก {n} ไฟล์",
      "WorkBuddy usage": "การใช้งาน WorkBuddy",
      "This month": "เดือนนี้",
      "Busiest models, all time": "โมเดลที่ใช้มากที่สุด ตลอดเวลา",
      "{n} tokens": "{n} โทเค็น",
      "{n} credits": "{n} เครดิต",
      "{n} calls": "เรียก {n} ครั้ง"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "แสดง \"อนุญาตเสมอ\" บนโทรศัพท์สำหรับคำขอที่อ่านไฟล์ในคอมพิวเตอร์เครื่องนี้เท่านั้น (อ่าน แสดงรายการ และค้นหาไฟล์) พื้นที่ทำงานและเครื่องมือจะถูกจดจำไว้ในคอมพิวเตอร์เครื่องนี้ และคำขอที่ตรงกันในภายหลังจะได้รับอนุญาตโดยไม่ต้องแสดงการ์ด",
      "s.workbuddy.alwaysList": "อนุญาตเสมอ (พื้นที่ทำงานและเครื่องมือ)",
      "s.workbuddy.alwaysNone": "ยังไม่มีสิ่งที่จดจำไว้",
      "s.workbuddy.alwaysForget": "ลืม",
      "s.workbuddy.alwaysForgetAll": "ลืมทั้งหมด",
      "s.workbuddy.alwaysError": "ไม่สามารถอ่านหรือเปลี่ยนรายการที่อนุญาตเสมอได้"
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
      "{n} more files": "ще файлів: {n}",
      "WorkBuddy usage": "Використання WorkBuddy",
      "This month": "Цього місяця",
      "Busiest models, all time": "Найуживаніші моделі, за весь час",
      "{n} tokens": "токенів: {n}",
      "{n} credits": "кредитів: {n}",
      "{n} calls": "викликів: {n}"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Пропонувати «Завжди дозволяти» на телефоні для запитів, які лише читають файли на цьому комп'ютері (читання, перелік і пошук). Робочий простір та інструмент запам'ятовуються на цьому комп'ютері, і подальші збіжні запити дозволяються без картки.",
      "s.workbuddy.alwaysList": "Завжди дозволено (робочий простір та інструмент)",
      "s.workbuddy.alwaysNone": "Нічого не запам'ятовано.",
      "s.workbuddy.alwaysForget": "Забути",
      "s.workbuddy.alwaysForgetAll": "Забути все",
      "s.workbuddy.alwaysError": "Не вдалося прочитати або змінити список того, що дозволено завжди"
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
      "{n} more files": "{n} और फ़ाइलें",
      "WorkBuddy usage": "WorkBuddy उपयोग",
      "This month": "इस महीने",
      "Busiest models, all time": "सबसे अधिक उपयोग किए गए मॉडल, अब तक",
      "{n} tokens": "{n} टोकन",
      "{n} credits": "{n} क्रेडिट",
      "{n} calls": "{n} कॉल"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "केवल इस कंप्यूटर की फ़ाइलें पढ़ने वाले अनुरोधों (फ़ाइलें पढ़ना, सूची देखना और खोजना) के लिए फ़ोन पर \"हमेशा अनुमति दें\" दिखाएँ। वर्कस्पेस और टूल इस कंप्यूटर पर याद रखे जाते हैं, और बाद के मेल खाते अनुरोध बिना कार्ड के अनुमत होते हैं।",
      "s.workbuddy.alwaysList": "हमेशा अनुमत (वर्कस्पेस और टूल)",
      "s.workbuddy.alwaysNone": "कुछ भी याद नहीं रखा गया है।",
      "s.workbuddy.alwaysForget": "भूलें",
      "s.workbuddy.alwaysForgetAll": "सब भूलें",
      "s.workbuddy.alwaysError": "हमेशा अनुमत सूची पढ़ी या बदली नहीं जा सकी"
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
      "{n} more files": "ještě {n} souborů",
      "WorkBuddy usage": "Využití WorkBuddy",
      "This month": "Tento měsíc",
      "Busiest models, all time": "Nejpoužívanější modely, celkově",
      "{n} tokens": "tokeny: {n}",
      "{n} credits": "kredity: {n}",
      "{n} calls": "volání: {n}"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "Nabízet na telefonu „Vždy povolit“ u požadavků, které jen čtou soubory na tomto počítači (čtení, výpis a hledání). Pracovní prostor a nástroj se zapamatují na tomto počítači a pozdější shodné požadavky se povolí bez karty.",
      "s.workbuddy.alwaysList": "Vždy povoleno (pracovní prostor a nástroj)",
      "s.workbuddy.alwaysNone": "Nic není zapamatováno.",
      "s.workbuddy.alwaysForget": "Zapomenout",
      "s.workbuddy.alwaysForgetAll": "Zapomenout vše",
      "s.workbuddy.alwaysError": "Seznam vždy povoleného se nepodařilo přečíst ani změnit"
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
      "{n} more files": "{n} ملفات أخرى",
      "WorkBuddy usage": "استخدام WorkBuddy",
      "This month": "هذا الشهر",
      "Busiest models, all time": "النماذج الأكثر استخدامًا، منذ البداية",
      "{n} tokens": "{n} رمز",
      "{n} credits": "{n} رصيد",
      "{n} calls": "{n} استدعاء"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "عرض \"السماح دائمًا\" على الهاتف للطلبات التي تقرأ ملفات هذا الكمبيوتر فقط (قراءتها وسردها والبحث فيها). تُحفظ مساحة العمل والأداة على هذا الكمبيوتر، ويُسمح بالطلبات المطابقة لاحقًا دون بطاقة.",
      "s.workbuddy.alwaysList": "مسموح دائمًا (مساحة العمل والأداة)",
      "s.workbuddy.alwaysNone": "لا شيء محفوظ.",
      "s.workbuddy.alwaysForget": "نسيان",
      "s.workbuddy.alwaysForgetAll": "نسيان الكل",
      "s.workbuddy.alwaysError": "تعذّرت قراءة قائمة المسموح دائمًا أو تغييرها"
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
      "{n} more files": "還有 {n} 個檔案",
      "WorkBuddy usage": "WorkBuddy 用量",
      "This month": "本月",
      "Busiest models, all time": "最常用的模型（全部時間）",
      "{n} tokens": "{n} token",
      "{n} credits": "{n} 額度",
      "{n} calls": "{n} 次呼叫"
    },
    "strings": {
      "s.workbuddy.alwaysAllow": "對只讀取這台電腦上檔案的請求（讀取、列出和搜尋檔案）在手機上提供「始終允許」。工作區和工具會記在這台電腦上，之後相符的請求無需卡片直接允許。",
      "s.workbuddy.alwaysList": "始終允許（工作區和工具）",
      "s.workbuddy.alwaysNone": "沒有記住任何內容。",
      "s.workbuddy.alwaysForget": "忘記",
      "s.workbuddy.alwaysForgetAll": "全部忘記",
      "s.workbuddy.alwaysError": "無法讀取或變更始終允許的清單"
    }
  }
}));
