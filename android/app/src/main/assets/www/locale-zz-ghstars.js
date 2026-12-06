'use strict';
// PhoneBox interface translations for the GitHub stars widget. See docs/DEVELOPMENT.md for the locale checks.
// Loads after locale-zz-night.js and uses its deep merge (check-release.py parses the literal below).
window.PhoneBoxLocaleData = Object.assign(pbNightMerge(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "w.ghstars.title": "GitHub stars",
      "w.ghstars.today": "{n} today",
      "w.ghstars.days": "{n} in {d} days",
      "w.ghstars.none": "List repositories (owner/name) in the widget's options",
      "w.ghstars.invalid": "Not a repository: use owner/name",
      "w.ghstars.notFound": "Not found, or not public",
      "w.ghstars.rateLimited": "GitHub's hourly limit is reached; it tries again later",
      "w.ghstars.network": "GitHub could not be reached",
      "w.ghstars.tooMany": "Over 8 repositories in all: not read",
      "w.ghstars.other": "GitHub did not answer as expected"
    }
  },
  "tr": {
    "strings": {
      "w.ghstars.title": "GitHub yıldızları",
      "w.ghstars.today": "bugün +{n}",
      "w.ghstars.days": "{d} günde +{n}",
      "w.ghstars.none": "Widget seçeneklerinde depoları listeleyin (sahip/ad)",
      "w.ghstars.invalid": "Depo değil: sahip/ad biçimini kullanın",
      "w.ghstars.notFound": "Bulunamadı ya da herkese açık değil",
      "w.ghstars.rateLimited": "GitHub saatlik sınırına ulaşıldı; daha sonra yeniden denenecek",
      "w.ghstars.network": "GitHub’a ulaşılamadı",
      "w.ghstars.tooMany": "Toplamda 8 depodan fazla: okunmadı",
      "w.ghstars.other": "GitHub beklendiği gibi yanıt vermedi"
    },
    "catalog": {
      "GitHub stars": "GitHub yıldızları",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Listelediğiniz herkese açık GitHub depolarının yıldız sayıları, dünden ve son haftadan bu yana değişimle.",
      "Repositories (owner/name, one per line; up to 8)": "Depolar (sahip/ad, her satıra bir tane; en fazla 8)",
      "Show the changes": "Değişimleri göster"
    }
  },
  "de": {
    "strings": {
      "w.ghstars.title": "GitHub-Sterne",
      "w.ghstars.today": "{n} heute",
      "w.ghstars.days": "{n} in {d} Tagen",
      "w.ghstars.none": "Liste die Repositorys (Besitzer/Name) in den Optionen des Widgets auf",
      "w.ghstars.invalid": "Kein Repository: Besitzer/Name verwenden",
      "w.ghstars.notFound": "Nicht gefunden oder nicht öffentlich",
      "w.ghstars.rateLimited": "Das stündliche Limit von GitHub ist erreicht; später neuer Versuch",
      "w.ghstars.network": "GitHub ist nicht erreichbar",
      "w.ghstars.tooMany": "Mehr als 8 Repositorys insgesamt: nicht gelesen",
      "w.ghstars.other": "GitHub hat nicht wie erwartet geantwortet"
    },
    "catalog": {
      "GitHub stars": "GitHub-Sterne",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Die Sterne der öffentlichen GitHub-Repositorys, die du auflistest, mit der Änderung seit gestern und in der letzten Woche.",
      "Repositories (owner/name, one per line; up to 8)": "Repositorys (Besitzer/Name, eines pro Zeile; bis zu 8)",
      "Show the changes": "Änderungen anzeigen"
    }
  },
  "fr": {
    "strings": {
      "w.ghstars.title": "Étoiles GitHub",
      "w.ghstars.today": "{n} aujourd’hui",
      "w.ghstars.days": "{n} en {d} jours",
      "w.ghstars.none": "Indiquez les dépôts (propriétaire/nom) dans les options du widget",
      "w.ghstars.invalid": "Pas un dépôt : utilisez propriétaire/nom",
      "w.ghstars.notFound": "Introuvable ou non public",
      "w.ghstars.rateLimited": "La limite horaire de GitHub est atteinte ; nouvel essai plus tard",
      "w.ghstars.network": "GitHub est injoignable",
      "w.ghstars.tooMany": "Plus de 8 dépôts au total : non lu",
      "w.ghstars.other": "GitHub n’a pas répondu comme prévu"
    },
    "catalog": {
      "GitHub stars": "Étoiles GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Le nombre d’étoiles des dépôts GitHub publics que vous indiquez, avec l’évolution depuis hier et sur la dernière semaine.",
      "Repositories (owner/name, one per line; up to 8)": "Dépôts (propriétaire/nom, un par ligne ; 8 au maximum)",
      "Show the changes": "Afficher les évolutions"
    }
  },
  "es": {
    "strings": {
      "w.ghstars.title": "Estrellas de GitHub",
      "w.ghstars.today": "{n} hoy",
      "w.ghstars.days": "{n} en {d} días",
      "w.ghstars.none": "Indica los repositorios (propietario/nombre) en las opciones del widget",
      "w.ghstars.invalid": "No es un repositorio: usa propietario/nombre",
      "w.ghstars.notFound": "No encontrado o no público",
      "w.ghstars.rateLimited": "Se alcanzó el límite por hora de GitHub; se volverá a intentar más tarde",
      "w.ghstars.network": "No se puede conectar con GitHub",
      "w.ghstars.tooMany": "Más de 8 repositorios en total: no se lee",
      "w.ghstars.other": "GitHub no respondió como se esperaba"
    },
    "catalog": {
      "GitHub stars": "Estrellas de GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Las estrellas de los repositorios públicos de GitHub que indiques, con el cambio desde ayer y en la última semana.",
      "Repositories (owner/name, one per line; up to 8)": "Repositorios (propietario/nombre, uno por línea; hasta 8)",
      "Show the changes": "Mostrar los cambios"
    }
  },
  "it": {
    "strings": {
      "w.ghstars.title": "Stelle GitHub",
      "w.ghstars.today": "{n} oggi",
      "w.ghstars.days": "{n} in {d} giorni",
      "w.ghstars.none": "Elenca i repository (proprietario/nome) nelle opzioni del widget",
      "w.ghstars.invalid": "Non è un repository: usa proprietario/nome",
      "w.ghstars.notFound": "Non trovato o non pubblico",
      "w.ghstars.rateLimited": "Raggiunto il limite orario di GitHub; nuovo tentativo più tardi",
      "w.ghstars.network": "GitHub non è raggiungibile",
      "w.ghstars.tooMany": "Più di 8 repository in tutto: non letto",
      "w.ghstars.other": "GitHub non ha risposto come previsto"
    },
    "catalog": {
      "GitHub stars": "Stelle GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Le stelle dei repository GitHub pubblici che elenchi, con la variazione da ieri e nell’ultima settimana.",
      "Repositories (owner/name, one per line; up to 8)": "Repository (proprietario/nome, uno per riga; fino a 8)",
      "Show the changes": "Mostra le variazioni"
    }
  },
  "pt": {
    "strings": {
      "w.ghstars.title": "Estrelas do GitHub",
      "w.ghstars.today": "{n} hoje",
      "w.ghstars.days": "{n} em {d} dias",
      "w.ghstars.none": "Indique os repositórios (dono/nome) nas opções do widget",
      "w.ghstars.invalid": "Não é um repositório: use dono/nome",
      "w.ghstars.notFound": "Não encontrado ou não público",
      "w.ghstars.rateLimited": "O limite por hora do GitHub foi atingido; nova tentativa mais tarde",
      "w.ghstars.network": "Não foi possível contactar o GitHub",
      "w.ghstars.tooMany": "Mais de 8 repositórios no total: não lido",
      "w.ghstars.other": "O GitHub não respondeu como esperado"
    },
    "catalog": {
      "GitHub stars": "Estrelas do GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "As estrelas dos repositórios públicos do GitHub que indicar, com a variação desde ontem e na última semana.",
      "Repositories (owner/name, one per line; up to 8)": "Repositórios (dono/nome, um por linha; até 8)",
      "Show the changes": "Mostrar as variações"
    }
  },
  "pt-BR": {
    "strings": {
      "w.ghstars.title": "Estrelas do GitHub",
      "w.ghstars.today": "{n} hoje",
      "w.ghstars.days": "{n} em {d} dias",
      "w.ghstars.none": "Liste os repositórios (dono/nome) nas opções do widget",
      "w.ghstars.invalid": "Não é um repositório: use dono/nome",
      "w.ghstars.notFound": "Não encontrado ou não público",
      "w.ghstars.rateLimited": "O limite por hora do GitHub foi atingido; nova tentativa mais tarde",
      "w.ghstars.network": "Não foi possível acessar o GitHub",
      "w.ghstars.tooMany": "Mais de 8 repositórios no total: não lido",
      "w.ghstars.other": "O GitHub não respondeu como esperado"
    },
    "catalog": {
      "GitHub stars": "Estrelas do GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "As estrelas dos repositórios públicos do GitHub que você listar, com a variação desde ontem e na última semana.",
      "Repositories (owner/name, one per line; up to 8)": "Repositórios (dono/nome, um por linha; até 8)",
      "Show the changes": "Mostrar as variações"
    }
  },
  "ro": {
    "strings": {
      "w.ghstars.title": "Stele GitHub",
      "w.ghstars.today": "{n} azi",
      "w.ghstars.days": "{n} în {d} zile",
      "w.ghstars.none": "Enumeră depozitele (proprietar/nume) în opțiunile widgetului",
      "w.ghstars.invalid": "Nu este un depozit: folosește proprietar/nume",
      "w.ghstars.notFound": "Negăsit sau nepublic",
      "w.ghstars.rateLimited": "Limita orară a GitHub a fost atinsă; se reîncearcă mai târziu",
      "w.ghstars.network": "GitHub nu poate fi contactat",
      "w.ghstars.tooMany": "Peste 8 depozite în total: necitit",
      "w.ghstars.other": "GitHub nu a răspuns cum era de așteptat"
    },
    "catalog": {
      "GitHub stars": "Stele GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Numărul de stele al depozitelor GitHub publice pe care le enumeri, cu schimbarea de ieri și din ultima săptămână.",
      "Repositories (owner/name, one per line; up to 8)": "Depozite (proprietar/nume, câte unul pe rând; cel mult 8)",
      "Show the changes": "Afișează schimbările"
    }
  },
  "nl": {
    "strings": {
      "w.ghstars.title": "GitHub-sterren",
      "w.ghstars.today": "{n} vandaag",
      "w.ghstars.days": "{n} in {d} dagen",
      "w.ghstars.none": "Zet de repository’s (eigenaar/naam) in de opties van de widget",
      "w.ghstars.invalid": "Geen repository: gebruik eigenaar/naam",
      "w.ghstars.notFound": "Niet gevonden of niet openbaar",
      "w.ghstars.rateLimited": "De uurlimiet van GitHub is bereikt; later opnieuw",
      "w.ghstars.network": "GitHub is niet bereikbaar",
      "w.ghstars.tooMany": "Meer dan 8 repository’s in totaal: niet gelezen",
      "w.ghstars.other": "GitHub antwoordde niet zoals verwacht"
    },
    "catalog": {
      "GitHub stars": "GitHub-sterren",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Het aantal sterren van de openbare GitHub-repository’s die je opgeeft, met de verandering sinds gisteren en in de afgelopen week.",
      "Repositories (owner/name, one per line; up to 8)": "Repository’s (eigenaar/naam, één per regel; maximaal 8)",
      "Show the changes": "Veranderingen tonen"
    }
  },
  "pl": {
    "strings": {
      "w.ghstars.title": "Gwiazdki GitHub",
      "w.ghstars.today": "{n} dziś",
      "w.ghstars.days": "{n} w {d} dni",
      "w.ghstars.none": "Wpisz repozytoria (właściciel/nazwa) w opcjach widżetu",
      "w.ghstars.invalid": "To nie repozytorium: użyj właściciel/nazwa",
      "w.ghstars.notFound": "Nie znaleziono lub niepubliczne",
      "w.ghstars.rateLimited": "Osiągnięto godzinny limit GitHuba; ponowna próba później",
      "w.ghstars.network": "Nie można połączyć się z GitHubem",
      "w.ghstars.tooMany": "Ponad 8 repozytoriów łącznie: nie odczytano",
      "w.ghstars.other": "GitHub nie odpowiedział zgodnie z oczekiwaniami"
    },
    "catalog": {
      "GitHub stars": "Gwiazdki GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Liczba gwiazdek publicznych repozytoriów GitHub z Twojej listy, ze zmianą od wczoraj i w ostatnim tygodniu.",
      "Repositories (owner/name, one per line; up to 8)": "Repozytoria (właściciel/nazwa, jedno w wierszu; do 8)",
      "Show the changes": "Pokaż zmiany"
    }
  },
  "ru": {
    "strings": {
      "w.ghstars.title": "Звёзды GitHub",
      "w.ghstars.today": "{n} сегодня",
      "w.ghstars.days": "{n} за {d} дн.",
      "w.ghstars.none": "Укажите репозитории (владелец/имя) в настройках виджета",
      "w.ghstars.invalid": "Не репозиторий: используйте владелец/имя",
      "w.ghstars.notFound": "Не найден или не публичный",
      "w.ghstars.rateLimited": "Достигнут часовой лимит GitHub; повтор позже",
      "w.ghstars.network": "Нет связи с GitHub",
      "w.ghstars.tooMany": "Больше 8 репозиториев всего: не читается",
      "w.ghstars.other": "GitHub ответил не так, как ожидалось"
    },
    "catalog": {
      "GitHub stars": "Звёзды GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Число звёзд публичных репозиториев GitHub из вашего списка, с изменением со вчерашнего дня и за последнюю неделю.",
      "Repositories (owner/name, one per line; up to 8)": "Репозитории (владелец/имя, по одному в строке; до 8)",
      "Show the changes": "Показывать изменения"
    }
  },
  "el": {
    "strings": {
      "w.ghstars.title": "Αστέρια GitHub",
      "w.ghstars.today": "{n} σήμερα",
      "w.ghstars.days": "{n} σε {d} ημέρες",
      "w.ghstars.none": "Γράψτε τα αποθετήρια (κάτοχος/όνομα) στις επιλογές του γραφικού στοιχείου",
      "w.ghstars.invalid": "Δεν είναι αποθετήριο: χρησιμοποιήστε κάτοχος/όνομα",
      "w.ghstars.notFound": "Δεν βρέθηκε ή δεν είναι δημόσιο",
      "w.ghstars.rateLimited": "Συμπληρώθηκε το ωριαίο όριο του GitHub· νέα προσπάθεια αργότερα",
      "w.ghstars.network": "Δεν υπάρχει σύνδεση με το GitHub",
      "w.ghstars.tooMany": "Πάνω από 8 αποθετήρια συνολικά: δεν διαβάζεται",
      "w.ghstars.other": "Το GitHub δεν απάντησε όπως αναμενόταν"
    },
    "catalog": {
      "GitHub stars": "Αστέρια GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Τα αστέρια των δημόσιων αποθετηρίων GitHub που ορίζετε, με τη μεταβολή από χθες και την τελευταία εβδομάδα.",
      "Repositories (owner/name, one per line; up to 8)": "Αποθετήρια (κάτοχος/όνομα, ένα ανά γραμμή· έως 8)",
      "Show the changes": "Εμφάνιση μεταβολών"
    }
  },
  "vi": {
    "strings": {
      "w.ghstars.title": "Số sao GitHub",
      "w.ghstars.today": "{n} hôm nay",
      "w.ghstars.days": "{n} trong {d} ngày",
      "w.ghstars.none": "Liệt kê kho mã (chủ sở hữu/tên) trong tùy chọn của tiện ích",
      "w.ghstars.invalid": "Không phải kho mã: dùng chủ sở hữu/tên",
      "w.ghstars.notFound": "Không tìm thấy hoặc không công khai",
      "w.ghstars.rateLimited": "Đã chạm giới hạn mỗi giờ của GitHub; sẽ thử lại sau",
      "w.ghstars.network": "Không kết nối được GitHub",
      "w.ghstars.tooMany": "Quá 8 kho mã tổng cộng: không đọc",
      "w.ghstars.other": "GitHub không trả lời như mong đợi"
    },
    "catalog": {
      "GitHub stars": "Số sao GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Số sao của các kho mã GitHub công khai bạn liệt kê, kèm thay đổi từ hôm qua và trong tuần qua.",
      "Repositories (owner/name, one per line; up to 8)": "Kho mã (chủ sở hữu/tên, mỗi dòng một kho; tối đa 8)",
      "Show the changes": "Hiện thay đổi"
    }
  },
  "zh": {
    "strings": {
      "w.ghstars.title": "GitHub 星标",
      "w.ghstars.today": "今天 {n}",
      "w.ghstars.days": "{d} 天内 {n}",
      "w.ghstars.none": "在小组件选项中列出仓库（所有者/名称）",
      "w.ghstars.invalid": "不是仓库：请使用 所有者/名称",
      "w.ghstars.notFound": "未找到，或不是公开仓库",
      "w.ghstars.rateLimited": "已达到 GitHub 每小时上限，稍后重试",
      "w.ghstars.network": "无法连接 GitHub",
      "w.ghstars.tooMany": "总数超过 8 个仓库：未读取",
      "w.ghstars.other": "GitHub 的回应不符合预期"
    },
    "catalog": {
      "GitHub stars": "GitHub 星标",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "你列出的公开 GitHub 仓库的星标数，以及与昨天和过去一周相比的变化。",
      "Repositories (owner/name, one per line; up to 8)": "仓库（所有者/名称，每行一个；最多 8 个）",
      "Show the changes": "显示变化"
    }
  },
  "ja": {
    "strings": {
      "w.ghstars.title": "GitHub スター",
      "w.ghstars.today": "今日 {n}",
      "w.ghstars.days": "{d} 日で {n}",
      "w.ghstars.none": "ウィジェットのオプションにリポジトリ（オーナー/名前）を入力してください",
      "w.ghstars.invalid": "リポジトリではありません：オーナー/名前 で入力してください",
      "w.ghstars.notFound": "見つからないか、公開されていません",
      "w.ghstars.rateLimited": "GitHub の1時間あたりの上限に達しました。あとで再試行します",
      "w.ghstars.network": "GitHub に接続できません",
      "w.ghstars.tooMany": "合計 8 リポジトリを超えています：読み込みません",
      "w.ghstars.other": "GitHub から想定外の応答がありました"
    },
    "catalog": {
      "GitHub stars": "GitHub スター",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "指定した公開 GitHub リポジトリのスター数と、昨日および過去1週間の変化。",
      "Repositories (owner/name, one per line; up to 8)": "リポジトリ（オーナー/名前、1行に1つ。最大 8）",
      "Show the changes": "変化を表示"
    }
  },
  "ko": {
    "strings": {
      "w.ghstars.title": "GitHub 스타",
      "w.ghstars.today": "오늘 {n}",
      "w.ghstars.days": "{d}일 동안 {n}",
      "w.ghstars.none": "위젯 옵션에 저장소(소유자/이름)를 입력하세요",
      "w.ghstars.invalid": "저장소가 아닙니다: 소유자/이름 형식을 사용하세요",
      "w.ghstars.notFound": "찾을 수 없거나 공개되지 않음",
      "w.ghstars.rateLimited": "GitHub 시간당 한도에 도달했습니다. 나중에 다시 시도합니다",
      "w.ghstars.network": "GitHub에 연결할 수 없음",
      "w.ghstars.tooMany": "전체 8개 저장소 초과: 읽지 않음",
      "w.ghstars.other": "GitHub가 예상대로 응답하지 않았습니다"
    },
    "catalog": {
      "GitHub stars": "GitHub 스타",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "입력한 공개 GitHub 저장소의 스타 수와 어제 및 지난 한 주 동안의 변화.",
      "Repositories (owner/name, one per line; up to 8)": "저장소(소유자/이름, 한 줄에 하나; 최대 8개)",
      "Show the changes": "변화 표시"
    }
  },
  "id": {
    "strings": {
      "w.ghstars.title": "Bintang GitHub",
      "w.ghstars.today": "{n} hari ini",
      "w.ghstars.days": "{n} dalam {d} hari",
      "w.ghstars.none": "Tulis repositori (pemilik/nama) di opsi widget",
      "w.ghstars.invalid": "Bukan repositori: gunakan pemilik/nama",
      "w.ghstars.notFound": "Tidak ditemukan atau tidak publik",
      "w.ghstars.rateLimited": "Batas per jam GitHub tercapai; dicoba lagi nanti",
      "w.ghstars.network": "GitHub tidak dapat dihubungi",
      "w.ghstars.tooMany": "Lebih dari 8 repositori seluruhnya: tidak dibaca",
      "w.ghstars.other": "GitHub tidak menjawab seperti yang diharapkan"
    },
    "catalog": {
      "GitHub stars": "Bintang GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Jumlah bintang repositori GitHub publik yang Anda tulis, dengan perubahan sejak kemarin dan selama seminggu terakhir.",
      "Repositories (owner/name, one per line; up to 8)": "Repositori (pemilik/nama, satu per baris; hingga 8)",
      "Show the changes": "Tampilkan perubahan"
    }
  },
  "th": {
    "strings": {
      "w.ghstars.title": "ดาว GitHub",
      "w.ghstars.today": "วันนี้ {n}",
      "w.ghstars.days": "{n} ใน {d} วัน",
      "w.ghstars.none": "ระบุที่เก็บ (เจ้าของ/ชื่อ) ในตัวเลือกของวิดเจ็ต",
      "w.ghstars.invalid": "ไม่ใช่ที่เก็บ: ใช้รูปแบบ เจ้าของ/ชื่อ",
      "w.ghstars.notFound": "ไม่พบ หรือไม่ได้เป็นสาธารณะ",
      "w.ghstars.rateLimited": "ถึงขีดจำกัดรายชั่วโมงของ GitHub แล้ว จะลองใหม่ภายหลัง",
      "w.ghstars.network": "เชื่อมต่อ GitHub ไม่ได้",
      "w.ghstars.tooMany": "เกิน 8 ที่เก็บรวมกัน: ไม่ได้อ่าน",
      "w.ghstars.other": "GitHub ไม่ได้ตอบกลับตามที่คาดไว้"
    },
    "catalog": {
      "GitHub stars": "ดาว GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "จำนวนดาวของที่เก็บ GitHub สาธารณะที่คุณระบุ พร้อมการเปลี่ยนแปลงตั้งแต่เมื่อวานและในสัปดาห์ที่ผ่านมา",
      "Repositories (owner/name, one per line; up to 8)": "ที่เก็บ (เจ้าของ/ชื่อ บรรทัดละหนึ่ง สูงสุด 8)",
      "Show the changes": "แสดงการเปลี่ยนแปลง"
    }
  },
  "uk": {
    "strings": {
      "w.ghstars.title": "Зірки GitHub",
      "w.ghstars.today": "{n} сьогодні",
      "w.ghstars.days": "{n} за {d} дн.",
      "w.ghstars.none": "Вкажіть репозиторії (власник/назва) в параметрах віджета",
      "w.ghstars.invalid": "Не репозиторій: використовуйте власник/назва",
      "w.ghstars.notFound": "Не знайдено або не публічний",
      "w.ghstars.rateLimited": "Досягнуто погодинного ліміту GitHub; повтор пізніше",
      "w.ghstars.network": "Немає зв’язку з GitHub",
      "w.ghstars.tooMany": "Понад 8 репозиторіїв загалом: не читається",
      "w.ghstars.other": "GitHub відповів не так, як очікувалося"
    },
    "catalog": {
      "GitHub stars": "Зірки GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Кількість зірок публічних репозиторіїв GitHub з вашого списку, зі зміною з учора та за останній тиждень.",
      "Repositories (owner/name, one per line; up to 8)": "Репозиторії (власник/назва, по одному в рядку; до 8)",
      "Show the changes": "Показувати зміни"
    }
  },
  "hi": {
    "strings": {
      "w.ghstars.title": "GitHub स्टार",
      "w.ghstars.today": "आज {n}",
      "w.ghstars.days": "{d} दिनों में {n}",
      "w.ghstars.none": "विजेट के विकल्पों में रिपॉज़िटरी (मालिक/नाम) लिखें",
      "w.ghstars.invalid": "रिपॉज़िटरी नहीं: मालिक/नाम लिखें",
      "w.ghstars.notFound": "नहीं मिली या सार्वजनिक नहीं है",
      "w.ghstars.rateLimited": "GitHub की प्रति घंटे की सीमा पूरी हो गई; बाद में फिर कोशिश होगी",
      "w.ghstars.network": "GitHub से संपर्क नहीं हो सका",
      "w.ghstars.tooMany": "कुल 8 से ज़्यादा रिपॉज़िटरी: नहीं पढ़ी गई",
      "w.ghstars.other": "GitHub ने अपेक्षा के अनुसार जवाब नहीं दिया"
    },
    "catalog": {
      "GitHub stars": "GitHub स्टार",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "आपकी लिखी सार्वजनिक GitHub रिपॉज़िटरी के स्टार, कल से और पिछले हफ़्ते के बदलाव के साथ।",
      "Repositories (owner/name, one per line; up to 8)": "रिपॉज़िटरी (मालिक/नाम, हर पंक्ति में एक; अधिकतम 8)",
      "Show the changes": "बदलाव दिखाएँ"
    }
  },
  "cs": {
    "strings": {
      "w.ghstars.title": "Hvězdy GitHub",
      "w.ghstars.today": "{n} dnes",
      "w.ghstars.days": "{n} za {d} dní",
      "w.ghstars.none": "Uveďte repozitáře (vlastník/název) v možnostech widgetu",
      "w.ghstars.invalid": "Není to repozitář: použijte vlastník/název",
      "w.ghstars.notFound": "Nenalezeno nebo není veřejné",
      "w.ghstars.rateLimited": "Hodinový limit GitHubu je vyčerpán; zkusí se to později",
      "w.ghstars.network": "GitHub není dostupný",
      "w.ghstars.tooMany": "Celkem přes 8 repozitářů: nenačteno",
      "w.ghstars.other": "GitHub neodpověděl podle očekávání"
    },
    "catalog": {
      "GitHub stars": "Hvězdy GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "Počty hvězd veřejných repozitářů GitHub, které uvedete, se změnou od včerejška a za poslední týden.",
      "Repositories (owner/name, one per line; up to 8)": "Repozitáře (vlastník/název, jeden na řádek; nejvýše 8)",
      "Show the changes": "Zobrazit změny"
    }
  },
  "ar": {
    "strings": {
      "w.ghstars.title": "نجوم GitHub",
      "w.ghstars.today": "{n} اليوم",
      "w.ghstars.days": "{n} خلال {d} أيام",
      "w.ghstars.none": "اكتب المستودعات (المالك/الاسم) في خيارات الأداة",
      "w.ghstars.invalid": "ليس مستودعًا: استخدم المالك/الاسم",
      "w.ghstars.notFound": "غير موجود أو غير عام",
      "w.ghstars.rateLimited": "تم بلوغ الحد الساعي لـ GitHub؛ ستُعاد المحاولة لاحقًا",
      "w.ghstars.network": "تعذّر الوصول إلى GitHub",
      "w.ghstars.tooMany": "أكثر من 8 مستودعات إجمالًا: لم يُقرأ",
      "w.ghstars.other": "لم يستجب GitHub كما هو متوقع"
    },
    "catalog": {
      "GitHub stars": "نجوم GitHub",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "عدد نجوم مستودعات GitHub العامة التي تكتبها، مع التغيّر منذ الأمس وخلال الأسبوع الماضي.",
      "Repositories (owner/name, one per line; up to 8)": "المستودعات (المالك/الاسم، واحد في كل سطر؛ حتى 8)",
      "Show the changes": "إظهار التغيّرات"
    }
  },
  "zh-Hant": {
    "strings": {
      "w.ghstars.title": "GitHub 星星",
      "w.ghstars.today": "今天 {n}",
      "w.ghstars.days": "{d} 天內 {n}",
      "w.ghstars.none": "在小工具選項中列出儲存庫（擁有者/名稱）",
      "w.ghstars.invalid": "不是儲存庫：請使用 擁有者/名稱",
      "w.ghstars.notFound": "找不到，或不是公開儲存庫",
      "w.ghstars.rateLimited": "已達到 GitHub 每小時上限，稍後重試",
      "w.ghstars.network": "無法連線到 GitHub",
      "w.ghstars.tooMany": "總數超過 8 個儲存庫：未讀取",
      "w.ghstars.other": "GitHub 的回應不如預期"
    },
    "catalog": {
      "GitHub stars": "GitHub 星星",
      "The star counts of the public GitHub repositories you list, with the change since yesterday and over the last week.": "你列出的公開 GitHub 儲存庫的星星數，以及與昨天和過去一週相比的變化。",
      "Repositories (owner/name, one per line; up to 8)": "儲存庫（擁有者/名稱，每行一個；最多 8 個）",
      "Show the changes": "顯示變化"
    }
  }
}));
