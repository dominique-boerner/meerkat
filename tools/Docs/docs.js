// Comments in the code are dimmed, and the prompt of a command is marked. Nothing else is coloured.
document.querySelectorAll('pre > code').forEach(code => {
  const lang = (code.className.match(/language-(\w+)/) || [])[1] || '';
  const escape = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  const raw = code.textContent.replace(/\n$/, '');
  code.dataset.raw = raw;
  code.innerHTML = raw.split('\n').map(line => {
    const text = escape(line), start = line.trimStart();
    if ((lang === 'cs' || lang === 'csharp') && start.startsWith('//')) return '<span class="c">' + text + '</span>';
    if (lang === 'xml' && start.startsWith('<!--')) return '<span class="c">' + text + '</span>';
    if ((lang === 'sh' || lang === 'powershell') && start.startsWith('#')) return '<span class="c">' + text + '</span>';
    if ((lang === 'sh' || lang === 'powershell') && start) return '<span class="p">&gt; </span>' + text;
    return text;
  }).join('\n');
});

// A button on every block copies what it shows, without the prompt.
document.querySelectorAll('pre').forEach(pre => {
  const code = pre.querySelector('code');
  if (!code || !navigator.clipboard) return;
  const button = document.createElement('button');
  button.type = 'button'; button.className = 'copy'; button.textContent = 'Copy';
  button.addEventListener('click', () => {
    navigator.clipboard.writeText(code.dataset.raw || code.textContent);
    button.textContent = 'Copied';
    setTimeout(() => button.textContent = 'Copy', 1400);
  });
  pre.appendChild(button);
});

// On a small screen the list of pages is folded until it is asked for.
const toc = document.getElementById('toc');
if (toc && matchMedia('(max-width:900px)').matches) toc.open = false;

// The list of contents follows the part that is being read.
const parts = [...document.querySelectorAll('.toc .parts a')];
const byId = Object.fromEntries(parts.map(a => [decodeURIComponent(a.getAttribute('href').slice(1)), a]));
const seen = new IntersectionObserver(entries => entries.forEach(entry => {
  if (entry.isIntersecting && byId[entry.target.id]) {
    parts.forEach(a => a.classList.remove('on'));
    byId[entry.target.id].classList.add('on');
  }
}), { rootMargin: '-90px 0px -70% 0px' });
document.querySelectorAll('article h2[id]').forEach(heading => seen.observe(heading));
