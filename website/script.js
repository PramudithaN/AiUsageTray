(() => {
  const ICONS = {
    claude: `<svg width="13" height="13" viewBox="0 0 24 24" fill="#D97757" aria-hidden="true"><path d="M4.709 15.955l4.72-2.647.08-.23-.08-.128H9.2l-.79-.048-2.698-.073-2.339-.097-2.266-.122-.571-.121L0 11.784l.055-.352.48-.321.686.06 1.52.103 2.278.158 1.652.097 2.449.255h.389l.055-.157-.134-.098-.103-.097-2.358-1.596-2.552-1.688-1.336-.972-.724-.491-.364-.462-.158-1.008.656-.722.881.06.225.061.893.686 1.908 1.476 2.491 1.833.365.304.145-.103.019-.073-.164-.274-1.355-2.446-1.446-2.49-.644-1.032-.17-.619a2.97 2.97 0 01-.104-.729L6.283.134 6.696 0l.996.134.42.364.62 1.414 1.002 2.229 1.555 3.03.456.898.243.832.091.255h.158V9.01l.128-1.706.237-2.095.23-2.695.08-.76.376-.91.747-.492.584.28.48.685-.067.444-.286 1.851-.559 2.903-.364 1.942h.212l.243-.242.985-1.306 1.652-2.064.73-.82.85-.904.547-.431h1.033l.76 1.129-.34 1.166-1.064 1.347-.881 1.142-1.264 1.7-.79 1.36.073.11.188-.02 2.856-.606 1.543-.28 1.841-.315.833.388.091.395-.328.807-1.969.486-2.309.462-3.439.813-.042.03.049.061 1.549.146.662.036h1.622l3.02.225.79.522.474.638-.079.485-1.215.62-1.64-.389-3.829-.91-1.312-.329h-.182v.11l1.093 1.068 2.006 1.81 2.509 2.33.127.578-.322.455-.34-.049-2.205-1.657-.851-.747-1.926-1.62h-.128v.17l.444.649 2.345 3.521.122 1.08-.17.353-.608.213-.668-.122-1.374-1.925-1.415-2.167-1.143-1.943-.14.08-.674 7.254-.316.37-.729.28-.607-.461-.322-.747.322-1.476.389-1.924.315-1.53.286-1.9.17-.632-.012-.042-.14.018-1.434 1.967-2.18 2.945-1.726 1.845-.414.164-.717-.37.067-.662.401-.589 2.388-3.036 1.44-1.882.93-1.086-.006-.158h-.055L4.132 18.56l-1.13.146-.487-.456.061-.746.231-.243 1.908-1.312-.006.006z"/></svg>`,
    gemini: `<svg width="13" height="13" viewBox="0 0 24 24" aria-hidden="true"><defs><clipPath id="gemClipSim"><path d="M12 1C12 7.075 16.925 12 23 12C16.925 12 12 16.925 12 23C12 16.925 7.075 12 1 12C7.075 12 12 7.075 12 1Z"/></clipPath><radialGradient id="gemBaseSim" cx="72%" cy="50%" r="75%"><stop offset="25%" stop-color="#4285F4"/><stop offset="85%" stop-color="#34A853"/></radialGradient><radialGradient id="gemYellowSim" cx="15%" cy="50%" r="55%"><stop offset="0%" stop-color="#FBBC04" stop-opacity="1"/><stop offset="100%" stop-color="#FBBC04" stop-opacity="0"/></radialGradient><radialGradient id="gemRedSim" cx="50%" cy="8%" r="55%"><stop offset="0%" stop-color="#EA4335" stop-opacity="1"/><stop offset="100%" stop-color="#EA4335" stop-opacity="0"/></radialGradient></defs><g clip-path="url(#gemClipSim)"><rect width="24" height="24" fill="url(#gemBaseSim)"/><rect width="24" height="24" fill="url(#gemYellowSim)"/><rect width="24" height="24" fill="url(#gemRedSim)"/></g></svg>`,
    copilot: `<svg width="13" height="13" viewBox="0 0 24 24" fill="#FFFFFF" fill-rule="evenodd" clip-rule="evenodd" aria-hidden="true"><path d="M21.92 10.75a6.68 6.68 0 0 0-.59-1.64A7.94 7.94 0 0 0 14.37 4h-4.74a7.94 7.94 0 0 0-6.96 5.11 6.68 6.68 0 0 0-.59 1.64A3.46 3.46 0 0 0 0 13.84v2.32a3.46 3.46 0 0 0 2.08 3.17A9.85 9.85 0 0 0 12 22a9.85 9.85 0 0 0 9.92-2.67A3.46 3.46 0 0 0 24 16.16v-2.32a3.46 3.46 0 0 0-2.08-3.09ZM9.5 16.5a1.5 1.5 0 1 1 0-3 1.5 1.5 0 0 1 0 3Zm5 0a1.5 1.5 0 1 1 0-3 1.5 1.5 0 0 1 0 3Z"/></svg>`,
    cursor: `<svg width="13" height="13" viewBox="0 0 24 24" aria-hidden="true"><path fill="#FFFFFF" d="M11.925 0L1.5 6v12l10.425-6V0z"/><path fill="#A3A3A3" d="M22.35 18V6L11.925 0v12l10.425 6z"/><path fill="#525252" d="M11.925 24l10.425-6-10.425-6L1.5 18l10.425 6z"/></svg>`,
  };

  const SCENARIOS = {
    healthy: [
      { name: 'Claude', icon: ICONS.claude, used: 42, reset: 'Resets in 2h 14m' },
      { name: 'Gemini Models', icon: ICONS.gemini, used: 31, reset: 'Resets in 3h 40m' },
      { name: 'Claude & GPT (AG)', icon: ICONS.claude, used: 58, reset: 'Resets in 1h 52m' },
      { name: 'GitHub Copilot', icon: ICONS.copilot, used: 24, reset: 'Resets in 14d' },
      { name: 'Cursor', icon: ICONS.cursor, used: 19, reset: 'Active' },
    ],
    warning: [
      { name: 'Claude', icon: ICONS.claude, used: 88, reset: 'Resets in 48m' },
      { name: 'Gemini Models', icon: ICONS.gemini, used: 54, reset: 'Resets in 2h 15m' },
      { name: 'Claude & GPT (AG)', icon: ICONS.claude, used: 76, reset: 'Resets in 1h 05m' },
      { name: 'GitHub Copilot', icon: ICONS.copilot, used: 41, reset: 'Resets in 14d' },
      { name: 'Cursor', icon: ICONS.cursor, used: 62, reset: 'Active' },
    ],
  };

  let metricMode = 'left'; // 'left' | 'used'
  let trayStyle = 'bar';   // 'bar' | 'ring'
  let scenario = 'healthy'; // 'healthy' | 'warning'
  let simOS = 'windows';   // 'windows' | 'macos'
  let isFlyoutOpen = true;

  const desktopPreview = document.getElementById('desktopPreview');
  const desktopBadge = document.getElementById('desktopBadge');
  const trayControlLabel = document.getElementById('trayControlLabel');
  const demoHint = document.getElementById('demoHint');
  const flyoutCard = document.getElementById('flyoutCard');
  const flyoutRows = document.getElementById('flyoutRows');
  const flyoutModeLabel = document.getElementById('flyoutModeLabel');
  const trayToggleBtn = document.getElementById('trayToggleBtn');
  const trayStyleBar = document.getElementById('trayStyleBar');
  const trayProviderLogo = document.getElementById('trayProviderLogo');
  const trayStyleRing = document.getElementById('trayStyleRing');
  const trayBarFill = document.getElementById('trayBarFill');
  const trayRingArc = document.getElementById('trayRingArc');
  const trayPctText = document.getElementById('trayPctText');
  const simRefreshBtn = document.getElementById('simRefreshBtn');

  function getStatusColor(usedPct) {
    if (usedPct >= 90) return '#FF5A4E';
    if (usedPct >= 70) return '#F59E0B';
    return '#6CB6FF';
  }

  function render() {
    const items = SCENARIOS[scenario];
    const busiest = items.reduce((max, item) => (item.used > max.used ? item : max), items[0]);
    const displayBusiest = metricMode === 'left' ? 100 - busiest.used : busiest.used;
    const trayColor = getStatusColor(busiest.used);

    flyoutModeLabel.textContent = metricMode === 'left' ? 'Showing % left (remaining)' : 'Showing % used';

    flyoutRows.innerHTML = items
      .map((item) => {
        const displayVal = metricMode === 'left' ? 100 - item.used : item.used;
        const barColor = getStatusColor(item.used);
        const labelText = metricMode === 'left' ? `${displayVal}% left` : `${displayVal}% used`;

        return `
          <div class="flyout-row">
            <div class="flyout-row-top">
              <span class="flyout-provider">
                <span class="provider-icon-wrap">${item.icon}</span>
                <span>${item.name}</span>
              </span>
              <span class="flyout-meta">
                <span>${item.reset}</span>
                <span class="flyout-pct" style="color:${barColor}">${labelText}</span>
              </span>
            </div>
            <div class="flyout-bar-track">
              <div class="flyout-bar-fill" style="width:${displayVal}%;background:${barColor}"></div>
            </div>
          </div>
        `;
      })
      .join('');

    trayPctText.textContent = `${displayBusiest}%`;
    trayProviderLogo.innerHTML = busiest.icon;
    trayBarFill.style.width = `${displayBusiest}%`;
    trayBarFill.style.backgroundColor = trayColor;

    const circumference = 56.55;
    const offset = circumference * (1 - displayBusiest / 100);
    trayRingArc.style.strokeDashoffset = offset.toFixed(2);
    trayRingArc.style.stroke = trayColor;

    if (trayStyle === 'bar') {
      trayStyleBar.classList.remove('is-hidden');
      trayStyleRing.classList.add('is-hidden');
    } else {
      trayStyleBar.classList.add('is-hidden');
      trayStyleRing.classList.remove('is-hidden');
    }

    flyoutCard.classList.toggle('is-collapsed', !isFlyoutOpen);
    trayToggleBtn.setAttribute('aria-expanded', String(isFlyoutOpen));

    const isMacSim = simOS === 'macos';
    if (desktopPreview) desktopPreview.classList.toggle('is-macos', isMacSim);
    if (desktopBadge) {
      desktopBadge.textContent = isMacSim ? 'macOS Menu Bar Preview' : 'Windows 11 System Tray Preview';
    }
    if (trayControlLabel) {
      trayControlLabel.textContent = isMacSim ? 'Menu Bar' : 'Tray Icon';
    }
    if (demoHint) {
      demoHint.textContent = isMacSim
        ? 'Try clicking the controls above or the AiUsageTray icon in the macOS menu bar.'
        : 'Try clicking the controls above or the AiUsageTray icon on the Windows taskbar.';
    }
  }

  function bindSegmented(containerId, attr, onChange) {
    const container = document.getElementById(containerId);
    if (!container) return;
    container.addEventListener('click', (e) => {
      const btn = e.target.closest('.seg-btn');
      if (!btn) return;
      container.querySelectorAll('.seg-btn').forEach((b) => b.classList.remove('is-active'));
      btn.classList.add('is-active');
      onChange(btn.dataset[attr]);
      render();
    });
  }

  bindSegmented('osToggle', 'os', (val) => {
    simOS = val;
  });

  bindSegmented('metricToggle', 'metric', (val) => {
    metricMode = val;
  });

  bindSegmented('styleToggle', 'style', (val) => {
    trayStyle = val;
  });

  bindSegmented('stateToggle', 'state', (val) => {
    scenario = val;
  });

  trayToggleBtn.addEventListener('click', () => {
    isFlyoutOpen = !isFlyoutOpen;
    render();
  });

  simRefreshBtn.addEventListener('click', () => {
    simRefreshBtn.classList.remove('is-spinning');
    void simRefreshBtn.offsetWidth;
    simRefreshBtn.classList.add('is-spinning');
  });

  function applyOSPrimaryButton() {
    const platform = (navigator.userAgentData?.platform || navigator.platform || '').toLowerCase();
    const ua = (navigator.userAgent || '').toLowerCase();
    const isMac = platform.includes('mac') || ua.includes('mac os') || ua.includes('macintosh');
    if (!isMac) return;

    simOS = 'macos';
    const osToggle = document.getElementById('osToggle');
    if (osToggle) {
      osToggle.querySelectorAll('.seg-btn').forEach((b) => {
        b.classList.toggle('is-active', b.dataset.os === 'macos');
      });
    }

    const heroRow = document.getElementById('heroCtaRow');
    const heroWin = document.getElementById('heroDownloadWin');
    const heroMac = document.getElementById('heroDownloadMac');
    if (heroRow && heroWin && heroMac) {
      heroRow.prepend(heroMac);
      heroMac.classList.remove('btn-secondary');
      heroMac.classList.add('btn-primary');
      heroWin.classList.remove('btn-primary');
      heroWin.classList.add('btn-secondary');
    }

    const footerActions = document.getElementById('footerCtaActions');
    const footerWin = document.getElementById('footerDownloadWin');
    const footerMac = document.getElementById('footerDownloadMac');
    if (footerActions && footerWin && footerMac) {
      footerActions.prepend(footerMac);
      footerMac.classList.remove('btn-outline-dark');
      footerMac.classList.add('btn-crimson');
      footerWin.classList.remove('btn-crimson');
      footerWin.classList.add('btn-outline-dark');
    }
  }

  applyOSPrimaryButton();
  render();
})();
