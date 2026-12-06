// PhoneBox interface translations for the Clipboard history widget. See docs/DEVELOPMENT.md for the locale checks.
// Merged deeply into the other packs: a plain top-level assign would replace whole language entries, and this file
// loads last among the locale-*.js files.
function pbClipboardMerge(prev, extra) {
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
window.PhoneBoxLocaleData = Object.assign(pbClipboardMerge(window.PhoneBoxLocaleData || {}, {
  "tr": {
    "catalog": {
      "Clipboard history": "Pano geçmişi",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Bilgisayarda kopyalanan son 10 metin (Windows); yalnızca bellekte tutulur, Windows'un gizli olarak işaretlediği kopyalar atlanır. Yeniden kopyalamak için birine dokun. Sen açana kadar hiçbir şey kaydedilmez.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Bilgisayarda kopyalananları hatırla ve telefonda göster; bunu gizli olarak işaretlemeyen uygulamalardan kopyalanan parolalar da görünür (yalnızca bellekte, sen kapatana kadar)",
      "Also paste it into the window in front after a tap": "Dokunduktan sonra öndeki pencereye de yapıştır"
    },
    "panel": {
      "Clear": "Temizle",
      "Clipboard": "Pano",
      "The computer refused it": "Bilgisayar reddetti",
      "The computer did not answer": "Bilgisayar yanıt vermedi",
      "Clipboard history works on Windows": "Pano geçmişi Windows'ta çalışır",
      "Turn on \"Remember what is copied\" in the widget's settings": "Bileşenin ayarlarında \"Kopyalananları hatırla\"yı aç",
      "Copy some text on the computer": "Bilgisayarda biraz metin kopyala",
      "Pasted": "Yapıştırıldı",
      "Copied on the computer": "Bilgisayarda kopyalandı"
    }
  },
  "de": {
    "catalog": {
      "Clipboard history": "Zwischenablage-Verlauf",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Die letzten 10 auf dem Computer kopierten Texte (Windows), nur im Arbeitsspeicher; Kopien, die Windows als privat markiert, werden übersprungen. Tippe auf einen, um ihn erneut zu kopieren. Nichts wird aufgezeichnet, bis du es einschaltest.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Merken, was auf dem Computer kopiert wird, und es auf dem Telefon zeigen, auch Passwörter aus Apps, die sie nicht als privat markieren (nur im Speicher, bis du es ausschaltest)",
      "Also paste it into the window in front after a tap": "Nach dem Tippen auch in das Fenster im Vordergrund einfügen"
    },
    "panel": {
      "Clear": "Leeren",
      "Clipboard": "Zwischenablage",
      "The computer refused it": "Der Computer hat abgelehnt",
      "The computer did not answer": "Der Computer hat nicht geantwortet",
      "Clipboard history works on Windows": "Der Zwischenablage-Verlauf funktioniert unter Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Schalte „Merken, was kopiert wird“ in den Einstellungen des Widgets ein",
      "Copy some text on the computer": "Kopiere einen Text auf dem Computer",
      "Pasted": "Eingefügt",
      "Copied on the computer": "Auf dem Computer kopiert"
    }
  },
  "fr": {
    "catalog": {
      "Clipboard history": "Historique du presse-papiers",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Les 10 derniers textes copiés sur l’ordinateur (Windows), gardés en mémoire uniquement ; les copies que Windows marque comme privées sont ignorées. Touchez-en un pour le recopier. Rien n’est enregistré tant que vous ne l’activez pas.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Mémoriser ce qui est copié sur l’ordinateur et l’afficher sur le téléphone, y compris les mots de passe des applications qui ne les marquent pas comme privés (en mémoire seulement, jusqu’à ce que vous désactiviez)",
      "Also paste it into the window in front after a tap": "Le coller aussi dans la fenêtre au premier plan après un appui"
    },
    "panel": {
      "Clear": "Effacer",
      "Clipboard": "Presse-papiers",
      "The computer refused it": "L’ordinateur a refusé",
      "The computer did not answer": "L’ordinateur n’a pas répondu",
      "Clipboard history works on Windows": "L’historique du presse-papiers fonctionne sous Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Activez « Mémoriser ce qui est copié » dans les réglages du widget",
      "Copy some text on the computer": "Copiez du texte sur l’ordinateur",
      "Pasted": "Collé",
      "Copied on the computer": "Copié sur l’ordinateur"
    }
  },
  "es": {
    "catalog": {
      "Clipboard history": "Historial del portapapeles",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Los últimos 10 textos copiados en el ordenador (Windows), guardados solo en memoria; se omiten las copias que Windows marca como privadas. Toca uno para volver a copiarlo. No se registra nada hasta que lo actives.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Recordar lo que se copia en el ordenador y mostrarlo en el teléfono, incluidas las contraseñas de apps que no las marcan como privadas (solo en memoria, hasta que lo desactives)",
      "Also paste it into the window in front after a tap": "Pegarlo también en la ventana en primer plano tras tocarlo"
    },
    "panel": {
      "Clear": "Borrar",
      "Clipboard": "Portapapeles",
      "The computer refused it": "El ordenador lo rechazó",
      "The computer did not answer": "El ordenador no respondió",
      "Clipboard history works on Windows": "El historial del portapapeles funciona en Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Activa «Recordar lo que se copia» en los ajustes del widget",
      "Copy some text on the computer": "Copia algún texto en el ordenador",
      "Pasted": "Pegado",
      "Copied on the computer": "Copiado en el ordenador"
    }
  },
  "it": {
    "catalog": {
      "Clipboard history": "Cronologia degli appunti",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Gli ultimi 10 testi copiati sul computer (Windows), tenuti solo in memoria; le copie che Windows segna come private vengono saltate. Tocca un testo per copiarlo di nuovo. Non viene registrato nulla finché non lo attivi.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Ricorda ciò che viene copiato sul computer e mostralo sul telefono, comprese le password delle app che non le segnano come private (solo in memoria, finché non lo disattivi)",
      "Also paste it into the window in front after a tap": "Incollalo anche nella finestra in primo piano dopo il tocco"
    },
    "panel": {
      "Clear": "Cancella",
      "Clipboard": "Appunti",
      "The computer refused it": "Il computer ha rifiutato",
      "The computer did not answer": "Il computer non ha risposto",
      "Clipboard history works on Windows": "La cronologia degli appunti funziona su Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Attiva «Ricorda ciò che viene copiato» nelle impostazioni del widget",
      "Copy some text on the computer": "Copia del testo sul computer",
      "Pasted": "Incollato",
      "Copied on the computer": "Copiato sul computer"
    }
  },
  "pt": {
    "catalog": {
      "Clipboard history": "Histórico da área de transferência",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Os últimos 10 textos copiados no computador (Windows), guardados só em memória; as cópias que o Windows marca como privadas são ignoradas. Toque num para o copiar de novo. Nada é registado até o ativar.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Lembrar o que é copiado no computador e mostrá-lo no telemóvel, incluindo palavras-passe de apps que não as marcam como privadas (só em memória, até o desligar)",
      "Also paste it into the window in front after a tap": "Também colar na janela em primeiro plano depois de tocar"
    },
    "panel": {
      "Clear": "Limpar",
      "Clipboard": "Área de transferência",
      "The computer refused it": "O computador recusou",
      "The computer did not answer": "O computador não respondeu",
      "Clipboard history works on Windows": "O histórico da área de transferência funciona no Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Ative «Lembrar o que é copiado» nas definições do widget",
      "Copy some text on the computer": "Copie algum texto no computador",
      "Pasted": "Colado",
      "Copied on the computer": "Copiado no computador"
    }
  },
  "pt-BR": {
    "catalog": {
      "Clipboard history": "Histórico da área de transferência",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Os últimos 10 textos copiados no computador (Windows), guardados só na memória; cópias que o Windows marca como privadas são ignoradas. Toque em um para copiá-lo de novo. Nada é gravado até você ativar.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Lembrar o que é copiado no computador e mostrar no celular, incluindo senhas de apps que não as marcam como privadas (só na memória, até você desligar)",
      "Also paste it into the window in front after a tap": "Também colar na janela em primeiro plano depois de tocar"
    },
    "panel": {
      "Clear": "Limpar",
      "Clipboard": "Área de transferência",
      "The computer refused it": "O computador recusou",
      "The computer did not answer": "O computador não respondeu",
      "Clipboard history works on Windows": "O histórico da área de transferência funciona no Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Ligue \"Lembrar o que é copiado\" nas configurações do widget",
      "Copy some text on the computer": "Copie algum texto no computador",
      "Pasted": "Colado",
      "Copied on the computer": "Copiado no computador"
    }
  },
  "ro": {
    "catalog": {
      "Clipboard history": "Istoric clipboard",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Ultimele 10 texte copiate pe calculator (Windows), păstrate doar în memorie; copiile pe care Windows le marchează ca private sunt omise. Atinge unul ca să-l copiezi din nou. Nimic nu se înregistrează până nu activezi.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Ține minte ce se copiază pe calculator și arată pe telefon, inclusiv parolele din aplicațiile care nu le marchează ca private (doar în memorie, până îl oprești)",
      "Also paste it into the window in front after a tap": "Lipește-l și în fereastra din prim-plan după atingere"
    },
    "panel": {
      "Clear": "Șterge",
      "Clipboard": "Clipboard",
      "The computer refused it": "Calculatorul a refuzat",
      "The computer did not answer": "Calculatorul nu a răspuns",
      "Clipboard history works on Windows": "Istoricul clipboard funcționează pe Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Pornește „Ține minte ce se copiază” în setările widgetului",
      "Copy some text on the computer": "Copiază un text pe calculator",
      "Pasted": "Lipit",
      "Copied on the computer": "Copiat pe calculator"
    }
  },
  "nl": {
    "catalog": {
      "Clipboard history": "Klembordgeschiedenis",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "De laatste 10 teksten die op de computer zijn gekopieerd (Windows), alleen in het geheugen; kopieën die Windows als privé markeert, worden overgeslagen. Tik op een tekst om die opnieuw te kopiëren. Er wordt niets vastgelegd tot je het inschakelt.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Onthouden wat er op de computer wordt gekopieerd en het op de telefoon tonen, ook wachtwoorden uit apps die ze niet als privé markeren (alleen in het geheugen, tot je dit uitzet)",
      "Also paste it into the window in front after a tap": "Na een tik ook in het venster op de voorgrond plakken"
    },
    "panel": {
      "Clear": "Wissen",
      "Clipboard": "Klembord",
      "The computer refused it": "De computer weigerde het",
      "The computer did not answer": "De computer antwoordde niet",
      "Clipboard history works on Windows": "Klembordgeschiedenis werkt op Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Zet ‘Onthouden wat er wordt gekopieerd’ aan in de instellingen van de widget",
      "Copy some text on the computer": "Kopieer wat tekst op de computer",
      "Pasted": "Geplakt",
      "Copied on the computer": "Gekopieerd op de computer"
    }
  },
  "pl": {
    "catalog": {
      "Clipboard history": "Historia schowka",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Ostatnie 10 tekstów skopiowanych na komputerze (Windows), trzymanych tylko w pamięci; kopie, które Windows oznacza jako prywatne, są pomijane. Dotknij jednego, aby skopiować go ponownie. Nic nie jest zapisywane, dopóki tego nie włączysz.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Zapamiętuj, co jest kopiowane na komputerze, i pokazuj to na telefonie, także hasła z aplikacji, które nie oznaczają ich jako prywatne (tylko w pamięci, dopóki tego nie wyłączysz)",
      "Also paste it into the window in front after a tap": "Po dotknięciu wklej też w okno na pierwszym planie"
    },
    "panel": {
      "Clear": "Wyczyść",
      "Clipboard": "Schowek",
      "The computer refused it": "Komputer odmówił",
      "The computer did not answer": "Komputer nie odpowiedział",
      "Clipboard history works on Windows": "Historia schowka działa w systemie Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Włącz „Zapamiętuj, co jest kopiowane” w ustawieniach widżetu",
      "Copy some text on the computer": "Skopiuj jakiś tekst na komputerze",
      "Pasted": "Wklejono",
      "Copied on the computer": "Skopiowano na komputerze"
    }
  },
  "ru": {
    "catalog": {
      "Clipboard history": "История буфера обмена",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Последние 10 текстов, скопированных на компьютере (Windows), только в памяти; копии, которые Windows помечает как личные, пропускаются. Нажмите на текст, чтобы скопировать его снова. Ничего не записывается, пока вы это не включите.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Запоминать то, что копируется на компьютере, и показывать это на телефоне, включая пароли из приложений, которые не помечают их как личные (только в памяти, пока вы это не выключите)",
      "Also paste it into the window in front after a tap": "После нажатия также вставлять в окно на переднем плане"
    },
    "panel": {
      "Clear": "Очистить",
      "Clipboard": "Буфер обмена",
      "The computer refused it": "Компьютер отказал",
      "The computer did not answer": "Компьютер не ответил",
      "Clipboard history works on Windows": "История буфера обмена работает в Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Включите «Запоминать то, что копируется» в настройках виджета",
      "Copy some text on the computer": "Скопируйте какой-нибудь текст на компьютере",
      "Pasted": "Вставлено",
      "Copied on the computer": "Скопировано на компьютере"
    }
  },
  "el": {
    "catalog": {
      "Clipboard history": "Ιστορικό προχείρου",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Τα τελευταία 10 κείμενα που αντιγράφηκαν στον υπολογιστή (Windows), μόνο στη μνήμη· τα αντίγραφα που τα Windows σημειώνουν ως ιδιωτικά παραλείπονται. Πάτησε ένα για να το αντιγράψεις ξανά. Τίποτα δεν καταγράφεται μέχρι να το ενεργοποιήσεις.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Να θυμάται τι αντιγράφεται στον υπολογιστή και να το δείχνει στο τηλέφωνο, μαζί με κωδικούς από εφαρμογές που δεν τους σημειώνουν ως ιδιωτικούς (μόνο στη μνήμη, μέχρι να το απενεργοποιήσεις)",
      "Also paste it into the window in front after a tap": "Επικόλληση και στο παράθυρο στο προσκήνιο μετά το πάτημα"
    },
    "panel": {
      "Clear": "Εκκαθάριση",
      "Clipboard": "Πρόχειρο",
      "The computer refused it": "Ο υπολογιστής αρνήθηκε",
      "The computer did not answer": "Ο υπολογιστής δεν απάντησε",
      "Clipboard history works on Windows": "Το ιστορικό προχείρου λειτουργεί στα Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Ενεργοποίησε το «Να θυμάται τι αντιγράφεται» στις ρυθμίσεις του widget",
      "Copy some text on the computer": "Αντίγραψε κάποιο κείμενο στον υπολογιστή",
      "Pasted": "Επικολλήθηκε",
      "Copied on the computer": "Αντιγράφηκε στον υπολογιστή"
    }
  },
  "vi": {
    "catalog": {
      "Clipboard history": "Lịch sử khay nhớ tạm",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "10 đoạn văn bản gần nhất được sao chép trên máy tính (Windows), chỉ giữ trong bộ nhớ; các bản sao Windows đánh dấu là riêng tư sẽ bị bỏ qua. Chạm vào một mục để sao chép lại. Không ghi lại gì cho đến khi bạn bật.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Ghi nhớ những gì được sao chép trên máy tính và hiện trên điện thoại, kể cả mật khẩu từ ứng dụng không đánh dấu chúng là riêng tư (chỉ trong bộ nhớ, cho đến khi bạn tắt)",
      "Also paste it into the window in front after a tap": "Cũng dán vào cửa sổ phía trước sau khi chạm"
    },
    "panel": {
      "Clear": "Xóa",
      "Clipboard": "Khay nhớ tạm",
      "The computer refused it": "Máy tính đã từ chối",
      "The computer did not answer": "Máy tính không trả lời",
      "Clipboard history works on Windows": "Lịch sử khay nhớ tạm hoạt động trên Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Bật \"Ghi nhớ những gì được sao chép\" trong cài đặt của tiện ích",
      "Copy some text on the computer": "Hãy sao chép một đoạn văn bản trên máy tính",
      "Pasted": "Đã dán",
      "Copied on the computer": "Đã sao chép trên máy tính"
    }
  },
  "zh": {
    "catalog": {
      "Clipboard history": "剪贴板历史",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "电脑上最近复制的 10 段文字（Windows），只保存在内存中；Windows 标记为私密的复制内容会被跳过。点按一项即可再次复制。在你开启之前不会记录任何内容。",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "记住在电脑上复制的内容并显示在手机上，包括未将密码标记为私密的应用中复制的密码（仅保存在内存中，直到你关闭此项）",
      "Also paste it into the window in front after a tap": "点按后也粘贴到前台窗口"
    },
    "panel": {
      "Clear": "清除",
      "Clipboard": "剪贴板",
      "The computer refused it": "电脑拒绝了",
      "The computer did not answer": "电脑没有响应",
      "Clipboard history works on Windows": "剪贴板历史仅适用于 Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "在小组件设置中开启“记住复制的内容”",
      "Copy some text on the computer": "在电脑上复制一些文字",
      "Pasted": "已粘贴",
      "Copied on the computer": "已在电脑上复制"
    }
  },
  "ja": {
    "catalog": {
      "Clipboard history": "クリップボード履歴",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "コンピューターで最近コピーした 10 件のテキスト（Windows）。メモリにのみ保持し、Windows が非公開としてマークしたコピーはスキップします。タップすると再びコピーします。オンにするまで何も記録されません。",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "コンピューターでコピーした内容を記憶してスマートフォンに表示する（非公開として扱わないアプリのパスワードも含む。メモリ内のみ、オフにするまで）",
      "Also paste it into the window in front after a tap": "タップ後に前面のウィンドウにも貼り付ける"
    },
    "panel": {
      "Clear": "消去",
      "Clipboard": "クリップボード",
      "The computer refused it": "コンピューターが拒否しました",
      "The computer did not answer": "コンピューターが応答しませんでした",
      "Clipboard history works on Windows": "クリップボード履歴は Windows で動作します",
      "Turn on \"Remember what is copied\" in the widget's settings": "ウィジェットの設定で「コピーした内容を記憶する」をオンにしてください",
      "Copy some text on the computer": "コンピューターでテキストをコピーしてください",
      "Pasted": "貼り付けました",
      "Copied on the computer": "コンピューターにコピーしました"
    }
  },
  "ko": {
    "catalog": {
      "Clipboard history": "클립보드 기록",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "컴퓨터에서 최근 복사한 텍스트 10개(Windows), 메모리에만 보관; Windows가 비공개로 표시한 복사본은 건너뜁니다. 하나를 탭하면 다시 복사합니다. 켜기 전까지는 아무것도 기록하지 않습니다.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "컴퓨터에서 복사한 내용을 기억해 휴대폰에 표시(비공개로 표시하지 않는 앱의 비밀번호 포함, 메모리에만, 끌 때까지)",
      "Also paste it into the window in front after a tap": "탭한 뒤 앞에 있는 창에도 붙여넣기"
    },
    "panel": {
      "Clear": "지우기",
      "Clipboard": "클립보드",
      "The computer refused it": "컴퓨터가 거부했습니다",
      "The computer did not answer": "컴퓨터가 응답하지 않았습니다",
      "Clipboard history works on Windows": "클립보드 기록은 Windows에서 작동합니다",
      "Turn on \"Remember what is copied\" in the widget's settings": "위젯 설정에서 \"복사한 내용 기억하기\"를 켜세요",
      "Copy some text on the computer": "컴퓨터에서 텍스트를 복사하세요",
      "Pasted": "붙여넣었습니다",
      "Copied on the computer": "컴퓨터에 복사했습니다"
    }
  },
  "id": {
    "catalog": {
      "Clipboard history": "Riwayat papan klip",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "10 teks terakhir yang disalin di komputer (Windows), hanya disimpan di memori; salinan yang ditandai Windows sebagai pribadi dilewati. Ketuk salah satu untuk menyalinnya lagi. Tidak ada yang direkam sampai kamu menyalakannya.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Ingat apa yang disalin di komputer dan tampilkan di ponsel, termasuk kata sandi dari aplikasi yang tidak menandainya sebagai pribadi (hanya di memori, sampai Anda mematikannya)",
      "Also paste it into the window in front after a tap": "Tempel juga ke jendela di depan setelah diketuk"
    },
    "panel": {
      "Clear": "Hapus",
      "Clipboard": "Papan klip",
      "The computer refused it": "Komputer menolaknya",
      "The computer did not answer": "Komputer tidak menjawab",
      "Clipboard history works on Windows": "Riwayat papan klip berfungsi di Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Nyalakan \"Ingat apa yang disalin\" di pengaturan widget",
      "Copy some text on the computer": "Salin sedikit teks di komputer",
      "Pasted": "Ditempel",
      "Copied on the computer": "Disalin di komputer"
    }
  },
  "th": {
    "catalog": {
      "Clipboard history": "ประวัติคลิปบอร์ด",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "ข้อความ 10 รายการล่าสุดที่คัดลอกบนคอมพิวเตอร์ (Windows) เก็บไว้ในหน่วยความจำเท่านั้น ข้ามสำเนาที่ Windows ทำเครื่องหมายว่าเป็นส่วนตัว แตะรายการเพื่อคัดลอกอีกครั้ง จะไม่มีการบันทึกจนกว่าคุณจะเปิด",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "จำสิ่งที่คัดลอกบนคอมพิวเตอร์และแสดงบนโทรศัพท์ รวมถึงรหัสผ่านจากแอปที่ไม่ได้ทำเครื่องหมายว่าเป็นส่วนตัว (ในหน่วยความจำเท่านั้น จนกว่าคุณจะปิด)",
      "Also paste it into the window in front after a tap": "วางลงในหน้าต่างด้านหน้าด้วยหลังจากแตะ"
    },
    "panel": {
      "Clear": "ล้าง",
      "Clipboard": "คลิปบอร์ด",
      "The computer refused it": "คอมพิวเตอร์ปฏิเสธ",
      "The computer did not answer": "คอมพิวเตอร์ไม่ตอบ",
      "Clipboard history works on Windows": "ประวัติคลิปบอร์ดใช้ได้บน Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "เปิด \"จำสิ่งที่คัดลอก\" ในการตั้งค่าวิดเจ็ต",
      "Copy some text on the computer": "คัดลอกข้อความบนคอมพิวเตอร์",
      "Pasted": "วางแล้ว",
      "Copied on the computer": "คัดลอกบนคอมพิวเตอร์แล้ว"
    }
  },
  "uk": {
    "catalog": {
      "Clipboard history": "Історія буфера обміну",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Останні 10 текстів, скопійованих на комп’ютері (Windows), лише в пам’яті; копії, які Windows позначає як приватні, пропускаються. Торкніться тексту, щоб скопіювати його знову. Нічого не записується, доки ви це не ввімкнете.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Запам’ятовувати те, що копіюється на комп’ютері, і показувати це на телефоні, зокрема паролі з застосунків, які не позначають їх як приватні (лише в пам’яті, доки ви це не вимкнете)",
      "Also paste it into the window in front after a tap": "Після дотику також вставляти у вікно на передньому плані"
    },
    "panel": {
      "Clear": "Очистити",
      "Clipboard": "Буфер обміну",
      "The computer refused it": "Комп’ютер відмовив",
      "The computer did not answer": "Комп’ютер не відповів",
      "Clipboard history works on Windows": "Історія буфера обміну працює у Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Увімкніть «Запам’ятовувати те, що копіюється» в налаштуваннях віджета",
      "Copy some text on the computer": "Скопіюйте якийсь текст на комп’ютері",
      "Pasted": "Вставлено",
      "Copied on the computer": "Скопійовано на комп’ютері"
    }
  },
  "hi": {
    "catalog": {
      "Clipboard history": "क्लिपबोर्ड इतिहास",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "कंप्यूटर पर कॉपी किए गए आख़िरी 10 टेक्स्ट (Windows), सिर्फ़ मेमोरी में; जिन कॉपी को Windows निजी के रूप में चिह्नित करता है, वे छोड़ दी जाती हैं। किसी एक पर टैप करके उसे फिर से कॉपी करें। जब तक आप इसे चालू नहीं करते, कुछ भी रिकॉर्ड नहीं होता।",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "कंप्यूटर पर कॉपी की गई चीज़ें याद रखें और फ़ोन पर दिखाएँ, उन ऐप के पासवर्ड भी जो उन्हें निजी नहीं बताते (सिर्फ़ मेमोरी में, जब तक आप इसे बंद न करें)",
      "Also paste it into the window in front after a tap": "टैप के बाद सामने वाली विंडो में पेस्ट भी करें"
    },
    "panel": {
      "Clear": "साफ़ करें",
      "Clipboard": "क्लिपबोर्ड",
      "The computer refused it": "कंप्यूटर ने मना कर दिया",
      "The computer did not answer": "कंप्यूटर ने जवाब नहीं दिया",
      "Clipboard history works on Windows": "क्लिपबोर्ड इतिहास Windows पर काम करता है",
      "Turn on \"Remember what is copied\" in the widget's settings": "विजेट की सेटिंग में \"कॉपी की गई चीज़ें याद रखें\" चालू करें",
      "Copy some text on the computer": "कंप्यूटर पर कुछ टेक्स्ट कॉपी करें",
      "Pasted": "पेस्ट किया गया",
      "Copied on the computer": "कंप्यूटर पर कॉपी किया गया"
    }
  },
  "cs": {
    "catalog": {
      "Clipboard history": "Historie schránky",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "Posledních 10 textů zkopírovaných v počítači (Windows), jen v paměti; kopie, které Windows označí jako soukromé, se přeskočí. Klepnutím text znovu zkopírujete. Dokud to nezapnete, nic se nezaznamenává.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "Pamatovat si, co se na počítači kopíruje, a ukazovat to na telefonu, včetně hesel z aplikací, které je neoznačují jako soukromá (jen v paměti, dokud to nevypnete)",
      "Also paste it into the window in front after a tap": "Po klepnutí vložit také do okna v popředí"
    },
    "panel": {
      "Clear": "Vymazat",
      "Clipboard": "Schránka",
      "The computer refused it": "Počítač to odmítl",
      "The computer did not answer": "Počítač neodpověděl",
      "Clipboard history works on Windows": "Historie schránky funguje ve Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "Zapněte „Pamatovat si, co se kopíruje“ v nastavení widgetu",
      "Copy some text on the computer": "Zkopírujte na počítači nějaký text",
      "Pasted": "Vloženo",
      "Copied on the computer": "Zkopírováno na počítači"
    }
  },
  "ar": {
    "catalog": {
      "Clipboard history": "سجل الحافظة",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "آخر 10 نصوص منسوخة على الكمبيوتر (Windows)، في الذاكرة فقط؛ يتم تخطي النسخ التي يضع عليها Windows علامة خاصة. اضغط على أحدها لنسخه مرة أخرى. لا يُسجَّل شيء حتى تفعّله.",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "تذكُّر ما يُنسخ على الكمبيوتر وعرضه على الهاتف، بما في ذلك كلمات المرور من التطبيقات التي لا تضع عليها علامة خاصة (في الذاكرة فقط، حتى توقفه)",
      "Also paste it into the window in front after a tap": "اللصق أيضًا في النافذة الأمامية بعد الضغط"
    },
    "panel": {
      "Clear": "مسح",
      "Clipboard": "الحافظة",
      "The computer refused it": "رفض الكمبيوتر الطلب",
      "The computer did not answer": "لم يستجب الكمبيوتر",
      "Clipboard history works on Windows": "يعمل سجل الحافظة على Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "شغّل \"تذكُّر ما يُنسخ\" في إعدادات الأداة",
      "Copy some text on the computer": "انسخ نصًا ما على الكمبيوتر",
      "Pasted": "تم اللصق",
      "Copied on the computer": "نُسخ على الكمبيوتر"
    }
  },
  "zh-Hant": {
    "catalog": {
      "Clipboard history": "剪貼簿記錄",
      "The last 10 texts copied on the computer (Windows), kept in memory only; copies Windows marks as private are skipped. Tap one to copy it again. Nothing is recorded until you switch it on.": "電腦上最近複製的 10 段文字（Windows），只保存在記憶體中；Windows 標記為私密的複製內容會被略過。點一下即可再次複製。在你開啟之前不會記錄任何內容。",
      "Remember what is copied on the computer and show it on the phone, including passwords from apps that don't mark them private (in memory only, until you turn this off)": "記住在電腦上複製的內容並顯示在手機上，包括未將密碼標記為私密的應用程式所複製的密碼（僅保存在記憶體中，直到你關閉此項）",
      "Also paste it into the window in front after a tap": "點按後也貼到前景視窗"
    },
    "panel": {
      "Clear": "清除",
      "Clipboard": "剪貼簿",
      "The computer refused it": "電腦拒絕了",
      "The computer did not answer": "電腦沒有回應",
      "Clipboard history works on Windows": "剪貼簿記錄僅適用於 Windows",
      "Turn on \"Remember what is copied\" in the widget's settings": "在小工具設定中開啟「記住複製的內容」",
      "Copy some text on the computer": "在電腦上複製一些文字",
      "Pasted": "已貼上",
      "Copied on the computer": "已在電腦上複製"
    }
  }
}));
