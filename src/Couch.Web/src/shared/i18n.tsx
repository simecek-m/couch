import { useEffect, useSyncExternalStore, type ReactNode } from 'react';
import type {
  AudioTarget,
  ConnectionFilter,
  ControllerConnection,
  DisplayTarget,
  Language,
  ModeChoice,
  ModeId,
  SteamAction,
  StepResult,
  ThemeColor,
  ThemeMode,
} from './types';
import type { DeviceStatus } from './ui';

/** Texty rozhraní. Hlášky, které vznikají na PC (chyby, výsledky kroků, lišta), jsou v Couch.Core/Localization/Texts.cs. */
const cs = {
  locale: 'cs-CZ',
  percent: (p: number) => `${p} %`,

  // Společné
  connecting: 'Připojuji…',
  connected: 'Připojeno',
  disconnected: 'Odpojeno',
  notConnected: 'Nepřipojeno',
  close: 'Zavřít',
  done: 'Hotovo',
  nowRunning: 'Teď běží',
  presets: 'Presety',
  presetPartial: 'Preset se nepřepnul celý',
  connectedDevices: 'Připojená zařízení',
  display: 'Obraz',
  audio: 'Zvuk',
  steam: 'Steam',
  /** Názvy presetů; malými písmeny kvůli pixelovému písmu. */
  modeNames: { couch: 'televize', desk: 'počítač' } as Record<ModeId, string>,
  displayTargets: { monitor: 'Monitor', tv: 'TV', both: 'Oba' } as Record<DisplayTarget, string>,
  audioTargets: { headphones: 'Sluchátka', tv: 'TV' } as Record<AudioTarget, string>,
  steamActions: { keep: 'Nechat být', window: 'Okno', bigPicture: 'Big Picture' } as Record<SteamAction, string>,
  stepNames: { display: 'Obraz', audio: 'Zvuk', steam: 'Steam' } as Record<StepResult['step'], string>,

  // Zařízení
  deviceStatus: { on: 'připojeno', off: 'odpojeno', problem: 'problém' } as Record<DeviceStatus, string>,
  controllerConnection: { none: 'Nepřipojeno', bluetooth: 'Bluetooth', usb: 'Kabel' } as Record<ControllerConnection, string>,
  battery: (p: number, charging: boolean) => `Baterie ${p} %${charging ? ', nabíjí se' : ''}`,
  batteryUnreadable: 'Baterie nejde přečíst',
  headsetOff: 'Vypnutá',
  charging: 'Nabíjí se',
  lowBattery: 'Slabá baterie',

  // Hlavní okno PC
  windowUnauthorized: 'Okno nemá přístup k Couchi. Otevři ho z ikony v liště.',
  presetSaveFailed: (m: string) => `Nastavení presetu se neuložilo: ${m}`,
  activationFailed: (m: string) => `Aktivace selhala: ${m}`,
  runPreset: 'Spustit preset',
  switching: 'Přepínám…',
  applyChanges: 'Použít změny',
  tryAgain: 'Zkusit znovu',
  active: 'Aktivní',
  tagSwitching: 'přepínám',
  tagActive: 'aktivní',
  settings: 'Nastavení',
  phoneServerDown: 'Server pro telefon neběží',
  whatPresetDoes: 'Co udělá preset',
  displayDesc: 'Kam posílat obraz',
  audioDesc: 'Kam posílat zvuk',
  steamDesc: 'Okno a Big Picture Steam zároveň spustí',
  reconnecting: 'Spojení s Couchem se obnovuje…',

  // Nastavení
  closeSettings: 'Zavřít nastavení',
  settingsSaveFailed: (m: string) => `Nastavení se neuložilo: ${m}`,
  appearanceSaveFailed: (m: string) => `Vzhled se neuložil: ${m}`,
  phoneRemoveFailed: (m: string) => `Telefon se nepodařilo odebrat: ${m}`,
  automatic: 'Automaticky',
  automaticWith: (name: string) => `Automaticky (${name})`,
  missingDevice: 'Nepřipojené zařízení',
  controller: 'Ovladač',
  modeChoices: { couch: 'Televize', desk: 'Počítač', none: 'Nic' } as Record<ModeChoice, string>,
  connectionChoices: { bluetoothOnly: 'Jen Bluetooth', any: 'Bluetooth i kabel' } as Record<ConnectionFilter, string>,
  onConnect: 'Po zapnutí',
  onConnectDesc: 'Který preset aktivovat, když DualSense zapneš.',
  onDisconnect: 'Po vypnutí',
  onDisconnectDesc: 'Který preset aktivovat, když ho vypneš nebo odpojíš.',
  reactTo: 'Reagovat na',
  reactToDesc: 'Připojení kabelem se dá ignorovat, třeba kvůli nabíjení.',
  controllerNote: 'Co přesně preset udělá s obrazem, zvukem a aplikacemi, nastavíš v hlavním okně u každého presetu.',
  devices: 'Zařízení',
  monitor: 'Monitor',
  tv: 'TV',
  headphones: 'Sluchátka',
  tvAudio: 'Zvuk TV',
  devicesNote: 'Couch je pozná podle názvu. Když se spletou, vyber je tady. Zvuk TV je vidět, jen když je TV zapnutá.',
  system: 'Systém',
  autostart: 'Spustit po přihlášení',
  autostartDesc: 'Couch se spustí s Windows a počká v oznamovací oblasti.',
  remoteControl: 'Ovládání z telefonu',
  remoteControlDesc: 'Zapne malý webový server na domácí síti. Vypnutý neposlouchá na žádném portu.',
  runningOn: 'Běží na',
  pairedPhones: 'Spárované telefony',
  noneYet: 'Zatím žádný.',
  lastSeen: (when: string) => `Naposledy ${when}`,
  remove: 'Odebrat',
  pairPhone: 'Spárovat telefon',
  pairAnotherPhone: 'Spárovat další telefon',
  appearance: 'Vzhled',
  themeMode: 'Režim',
  themeModeSystemDesc: 'Podle nastavení Windows, telefon podle svého systému.',
  themeModeDesc: 'Tmavý se hodí k televizi v šeru, světlý k monitoru přes den.',
  themeModes: { dark: 'Tmavý', light: 'Světlý', system: 'Systém' } as Record<ThemeMode, string>,
  themeColor: 'Barva',
  themeColorDesc: 'Tlačítka, přepínače a zvýraznění v okně i v telefonu.',
  themeColors: {
    pink: 'Růžová',
    orange: 'Oranžová',
    yellow: 'Žlutá',
    green: 'Zelená',
    teal: 'Tyrkys',
    blue: 'Modrá',
    violet: 'Fialová',
    coral: 'Korálová',
  } as Record<ThemeColor, string>,
  themePreviewButton: 'Spustit',
  appearanceNote: 'Změna se projeví hned, bez restartu.',
  language: 'Jazyk',

  // Párování na PC
  pairSteps: 'Kroky párování',
  pairStepScan: '1 · Naskenovat',
  pairStepConfirm: '2 · Potvrdit',
  pairStepDone: '3 · Hotovo',
  pairQr: 'QR kód pro spárování',
  newCode: 'Nový kód',
  preparingCode: 'Připravuji kód',
  scanWithCamera: 'Naskenuj kód fotoaparátem telefonu.',
  pairRequirements: 'Telefon musí být na stejné Wi-Fi jako PC. Kód platí 2 minuty a jde použít jen jednou.',
  orEnterCode: 'Nebo v aplikaci Couch na ploše telefonu zadej kód',
  codeAria: (spaced: string) => `Kód ${spaced}`,
  orOpenOnPhone: 'Nebo otevři v telefonu',
  codeExpired: 'Platnost kódu vypršela.',
  expiresIn: (time: string) => `Platnost vyprší za ${time}`,
  wantsControl: (name: ReactNode) => <>{name} chce ovládat tento počítač.</>,
  checkSameCode: 'Zkontroluj, že telefon ukazuje stejný kód',
  pairedCan: 'Spárovaný telefon může přepínat presety, měnit hlasitost a ovládat myš a klávesnici.',
  allow: 'Povolit',
  reject: 'Odmítnout',
  isPaired: (name: string) => `${name} je spárovaný`,
  findInSettings: 'Najdeš ho v Nastavení → Systém → Spárované telefony, kde ho můžeš kdykoli odebrat.',

  // Telefon
  pcUnreachable: 'PC je nedostupné. Běží Couch a je telefon na stejné Wi-Fi?',
  noLongerPaired: 'Telefon už není spárovaný',
  notPaired: 'Telefon není spárovaný',
  notPairedStandalone: 'Na PC otevři Couch → Nastavení → Ovládání z telefonu → Spárovat telefon a zadej sem kód, který se ukáže.',
  notPairedBrowser: 'Na PC otevři Couch → Nastavení → Ovládání z telefonu → Spárovat telefon a naskenuj QR kód fotoaparátem, nebo zadej kód.',
  enterCodeFromPc: 'Zadat kód z PC',
  switchFailed: (m: string) => `Přepnutí selhalo: ${m}`,
  steamRunning: 'Běží',
  steamNotRunning: 'Neběží',
  choosePreset: 'Vyber preset',
  switchingShort: 'Přepínám',
  currentSettings: 'Aktuální nastavení',
  choosePresetAbove: 'Vyber preset nahoře.',
  control: 'Ovládání',
  backToPresets: 'Zpět na presety',
  backToControl: 'Zpět na ovládání',
  volume: 'Hlasitost',
  muted: 'Ztlumeno',
  mute: 'Ztlumit',
  unmute: 'Zapnout zvuk',
  mouse: 'Myš',
  mouseDesc: 'Touchpad přes celý displej',
  keyboard: 'Klávesnice',
  keyboardDesc: 'Psaní a zkratky',
  touchpadArea: 'Plocha touchpadu',
  touchpadHint: 'Ovládej kurzor tažením prstu kdekoli tady',
  keyboardMode: 'Režim klávesnice',
  typing: 'Psaní',
  shortcuts: 'Zkratky',
  textForPc: 'Text pro PC',
  typePlaceholder: 'Klepni a piš. Text se posílá na PC průběžně.',
  backspace: 'Smazat',
  functionKeys: 'Funkční klávesy',
  spaceKey: 'Mezerník',
  /** Popisky zkratek podle kombinace kláves. */
  shortcutLabels: {
    esc: 'Zavřít, zpět',
    enter: 'Potvrdit',
    backspace: 'Smazat vlevo',
    delete: 'Smazat vpravo',
    tab: 'Další pole',
    'alt+tab': 'Přepnout okno',
    win: 'Nabídka Start',
    'win+d': 'Plocha',
    'alt+f4': 'Zavřít okno',
    'ctrl+z': 'Vrátit zpět',
    'ctrl+c': 'Kopírovat',
    'ctrl+v': 'Vložit',
    space: 'Pauza, přehrát',
  } as Record<string, string>,

  // Párování na telefonu
  defaultPhoneName: 'Telefon',
  pairRejected: 'Párování bylo na PC odmítnuto.',
  pairExpired: 'Párování vypršelo. Otevři ho na PC znovu a použij nový kód.',
  enterShortCode: 'Zadej šestimístný kód, který ukazuje Couch na PC.',
  pcUnreachableWifi: 'PC je nedostupné. Je telefon na stejné Wi-Fi?',
  pairWith: (host: string) => `Spárovat s ${host}`,
  pairIntro: 'Tímto telefonem pak půjde přepínat presety a ovládat PC.',
  codeFromPc: 'Kód z PC',
  whereOnPc: 'Na PC: Couch → Nastavení → Ovládání z telefonu → Spárovat telefon.',
  phoneNameQuestion: 'Jak se jmenuje tento telefon?',
  phoneNameHint: 'Uvidíš ho pod tímto jménem v Couchi na PC.',
  pair: 'Spárovat',
  confirmOnPc: 'Potvrď párování na PC',
  sameCodeOnPc: 'Na obrazovce PC musí být stejný kód. Pak klikni na Povolit.',
  waitingForPc: 'Čekám na PC',
  paired: 'Spárováno',
  rememberedStandalone: 'Couch si tento telefon pamatuje.',
  addToHomeIos:
    'Chceš Couch jako aplikaci na ploše? Sdílet → Přidat na plochu. Aplikace na ploše má na iPhonu vlastní úložiště, proto ji po otevření spáruj ještě jednou zadáním kódu z PC.',
  addToHomeAndroid: 'Přidej si Couch na plochu: menu prohlížeče → Přidat na plochu. Příště se otevře rovnou.',
  continue: 'Pokračovat',
};

export type Dict = typeof cs;

const en: Dict = {
  locale: 'en-US',
  percent: (p) => `${p}%`,

  connecting: 'Connecting…',
  connected: 'Connected',
  disconnected: 'Disconnected',
  notConnected: 'Not connected',
  close: 'Close',
  done: 'Done',
  nowRunning: 'Now running',
  presets: 'Presets',
  presetPartial: "The preset didn't fully switch",
  connectedDevices: 'Connected devices',
  display: 'Display',
  audio: 'Sound',
  steam: 'Steam',
  modeNames: { couch: 'tv', desk: 'computer' },
  displayTargets: { monitor: 'Monitor', tv: 'TV', both: 'Both' },
  audioTargets: { headphones: 'Headphones', tv: 'TV' },
  steamActions: { keep: 'Leave as is', window: 'Window', bigPicture: 'Big Picture' },
  stepNames: { display: 'Display', audio: 'Sound', steam: 'Steam' },

  deviceStatus: { on: 'connected', off: 'disconnected', problem: 'problem' },
  controllerConnection: { none: 'Not connected', bluetooth: 'Bluetooth', usb: 'Cable' },
  battery: (p, charging) => `Battery ${p}%${charging ? ', charging' : ''}`,
  batteryUnreadable: "Can't read the battery",
  headsetOff: 'Off',
  charging: 'Charging',
  lowBattery: 'Low battery',

  windowUnauthorized: "This window can't access Couch. Open it from the tray icon.",
  presetSaveFailed: (m) => `Preset settings weren't saved: ${m}`,
  activationFailed: (m) => `Activation failed: ${m}`,
  runPreset: 'Run preset',
  switching: 'Switching…',
  applyChanges: 'Apply changes',
  tryAgain: 'Try again',
  active: 'Active',
  tagSwitching: 'switching',
  tagActive: 'active',
  settings: 'Settings',
  phoneServerDown: "Phone server isn't running",
  whatPresetDoes: 'What the preset does',
  displayDesc: 'Where to send the picture',
  audioDesc: 'Where to send the sound',
  steamDesc: 'Window and Big Picture also start Steam',
  reconnecting: 'Reconnecting to Couch…',

  closeSettings: 'Close settings',
  settingsSaveFailed: (m) => `Settings weren't saved: ${m}`,
  appearanceSaveFailed: (m) => `Appearance wasn't saved: ${m}`,
  phoneRemoveFailed: (m) => `Couldn't remove the phone: ${m}`,
  automatic: 'Automatic',
  automaticWith: (name) => `Automatic (${name})`,
  missingDevice: 'Disconnected device',
  controller: 'Controller',
  modeChoices: { couch: 'TV', desk: 'Computer', none: 'Nothing' },
  connectionChoices: { bluetoothOnly: 'Bluetooth only', any: 'Bluetooth and cable' },
  onConnect: 'When turned on',
  onConnectDesc: 'Which preset to activate when you turn the DualSense on.',
  onDisconnect: 'When turned off',
  onDisconnectDesc: 'Which preset to activate when you turn it off or disconnect it.',
  reactTo: 'React to',
  reactToDesc: 'A cable connection can be ignored, for example while charging.',
  controllerNote: 'What each preset does with the display, sound and apps is set for each preset in the main window.',
  devices: 'Devices',
  monitor: 'Monitor',
  tv: 'TV',
  headphones: 'Headphones',
  tvAudio: 'TV sound',
  devicesNote: 'Couch recognizes them by name. If it mixes them up, pick them here. TV sound only shows up while the TV is on.',
  system: 'System',
  autostart: 'Start at sign-in',
  autostartDesc: 'Couch starts with Windows and waits in the notification area.',
  remoteControl: 'Phone control',
  remoteControlDesc: "Runs a small web server on your home network. When off, it doesn't listen on any port.",
  runningOn: 'Running at',
  pairedPhones: 'Paired phones',
  noneYet: 'None yet.',
  lastSeen: (when) => `Last seen ${when}`,
  remove: 'Remove',
  pairPhone: 'Pair a phone',
  pairAnotherPhone: 'Pair another phone',
  appearance: 'Appearance',
  themeMode: 'Mode',
  themeModeSystemDesc: 'Follows Windows; the phone follows its own system.',
  themeModeDesc: 'Dark suits a TV in a dim room, light suits a monitor during the day.',
  themeModes: { dark: 'Dark', light: 'Light', system: 'System' },
  themeColor: 'Color',
  themeColorDesc: 'Buttons, toggles and highlights in the window and on the phone.',
  themeColors: {
    pink: 'Pink',
    orange: 'Orange',
    yellow: 'Yellow',
    green: 'Green',
    teal: 'Teal',
    blue: 'Blue',
    violet: 'Violet',
    coral: 'Coral',
  },
  themePreviewButton: 'Run',
  appearanceNote: 'Changes apply right away, no restart needed.',
  language: 'Language',

  pairSteps: 'Pairing steps',
  pairStepScan: '1 · Scan',
  pairStepConfirm: '2 · Confirm',
  pairStepDone: '3 · Done',
  pairQr: 'Pairing QR code',
  newCode: 'New code',
  preparingCode: 'Preparing code',
  scanWithCamera: "Scan the code with your phone's camera.",
  pairRequirements: 'The phone must be on the same Wi-Fi as the PC. The code is valid for 2 minutes and works only once.',
  orEnterCode: 'Or enter this code in the Couch app on your home screen',
  codeAria: (spaced) => `Code ${spaced}`,
  orOpenOnPhone: 'Or open on your phone',
  codeExpired: 'The code has expired.',
  expiresIn: (time) => `Expires in ${time}`,
  wantsControl: (name) => <>{name} wants to control this PC.</>,
  checkSameCode: 'Check that the phone shows the same code',
  pairedCan: 'A paired phone can switch presets, change the volume and control the mouse and keyboard.',
  allow: 'Allow',
  reject: 'Reject',
  isPaired: (name) => `${name} is paired`,
  findInSettings: "You'll find it in Settings → System → Paired phones, where you can remove it at any time.",

  pcUnreachable: "Can't reach the PC. Is Couch running and is the phone on the same Wi-Fi?",
  noLongerPaired: 'This phone is no longer paired',
  notPaired: "This phone isn't paired",
  notPairedStandalone: 'On the PC, open Couch → Settings → Phone control → Pair a phone and enter the code it shows here.',
  notPairedBrowser: 'On the PC, open Couch → Settings → Phone control → Pair a phone and scan the QR code with your camera, or enter the code.',
  enterCodeFromPc: 'Enter code from PC',
  switchFailed: (m) => `Switching failed: ${m}`,
  steamRunning: 'Running',
  steamNotRunning: 'Not running',
  choosePreset: 'Choose a preset',
  switchingShort: 'Switching',
  currentSettings: 'Current settings',
  choosePresetAbove: 'Choose a preset above.',
  control: 'Control',
  backToPresets: 'Back to presets',
  backToControl: 'Back to control',
  volume: 'Volume',
  muted: 'Muted',
  mute: 'Mute',
  unmute: 'Unmute',
  mouse: 'Mouse',
  mouseDesc: 'Full-screen touchpad',
  keyboard: 'Keyboard',
  keyboardDesc: 'Typing and shortcuts',
  touchpadArea: 'Touchpad area',
  touchpadHint: 'Drag your finger anywhere here to move the cursor',
  keyboardMode: 'Keyboard mode',
  typing: 'Typing',
  shortcuts: 'Shortcuts',
  textForPc: 'Text for the PC',
  typePlaceholder: 'Tap and type. Text is sent to the PC as you go.',
  backspace: 'Delete',
  functionKeys: 'Function keys',
  spaceKey: 'Space',
  shortcutLabels: {
    esc: 'Close, back',
    enter: 'Confirm',
    backspace: 'Delete left',
    delete: 'Delete right',
    tab: 'Next field',
    'alt+tab': 'Switch window',
    win: 'Start menu',
    'win+d': 'Desktop',
    'alt+f4': 'Close window',
    'ctrl+z': 'Undo',
    'ctrl+c': 'Copy',
    'ctrl+v': 'Paste',
    space: 'Pause, play',
  },

  defaultPhoneName: 'Phone',
  pairRejected: 'Pairing was rejected on the PC.',
  pairExpired: 'Pairing expired. Start it again on the PC and use the new code.',
  enterShortCode: 'Enter the six-character code shown by Couch on the PC.',
  pcUnreachableWifi: "Can't reach the PC. Is the phone on the same Wi-Fi?",
  pairWith: (host) => `Pair with ${host}`,
  pairIntro: "You'll be able to switch presets and control the PC from this phone.",
  codeFromPc: 'Code from the PC',
  whereOnPc: 'On the PC: Couch → Settings → Phone control → Pair a phone.',
  phoneNameQuestion: "What's this phone called?",
  phoneNameHint: "That's the name you'll see in Couch on the PC.",
  pair: 'Pair',
  confirmOnPc: 'Confirm pairing on the PC',
  sameCodeOnPc: 'The PC screen must show the same code. Then click Allow.',
  waitingForPc: 'Waiting for the PC',
  paired: 'Paired',
  rememberedStandalone: 'Couch will remember this phone.',
  addToHomeIos:
    'Want Couch as a home screen app? Share → Add to Home Screen. On iPhone, home screen apps have their own storage, so pair it once more after opening it by entering the code from the PC.',
  addToHomeAndroid: 'Add Couch to your home screen: browser menu → Add to Home screen. Next time it opens straight away.',
  continue: 'Continue',
};

const DICTS: Record<Language, Dict> = { cs, en };

/** Jazyky v nabídce; název je vždy ve svém jazyce, ať se dá najít i po omylu přepnutý. */
export const LANGUAGE_NAMES: Record<Language, string> = { cs: 'Čeština', en: 'English' };

const STORE_KEY = 'couch.language';
export const LANGUAGES: Language[] = ['cs', 'en'];

function restore(): Language {
  try {
    const v = localStorage.getItem(STORE_KEY) as Language | null;
    if (v && LANGUAGES.includes(v)) return v;
  } catch {
    /* soukromý režim */
  }
  // Před prvním stavem ze serveru (nikdy nepřipojeno): odhad podle jazyka prohlížeče.
  const nav = (navigator.languages?.[0] ?? navigator.language ?? '').toLowerCase();
  return nav.startsWith('cs') ? 'cs' : 'en';
}

let setting: Language = restore();
const listeners = new Set<() => void>();

function subscribe(f: () => void) {
  listeners.add(f);
  return () => listeners.delete(f);
}

document.documentElement.lang = setting;

/** Nastaví jazyk ze stavu serveru a zapamatuje si ho pro příští start (obrazovka před připojením). */
export function setLanguage(l: Language) {
  if (!LANGUAGES.includes(l) || l === setting) return;
  setting = l;
  try {
    localStorage.setItem(STORE_KEY, l);
  } catch {
    /* soukromý režim */
  }
  document.documentElement.lang = l;
  listeners.forEach((f) => f());
}

/** Použije jazyk ze stavu serveru, kdykoli se změní. */
export function useLanguage(l: Language | undefined) {
  useEffect(() => {
    if (l) setLanguage(l);
  }, [l]);
}

/** Texty v aktuálním jazyce; komponenta se při změně jazyka překreslí. */
export function useT(): Dict {
  return DICTS[useSyncExternalStore(subscribe, () => setting)];
}
