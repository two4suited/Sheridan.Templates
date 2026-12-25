// Generates the template pages and the release notes, so the site never duplicates (and drifts from)
// the repository: the pages come from each template's README, template.json and project files and the
// list in the root README, and the release notes from the git history of templates/.
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const content = join(root, 'docs', 'src', 'content', 'docs');
const BASE = '/Sheridan.Templates';
const REPO = 'https://github.com/two4suited/Sheridan.Templates';

// The sidebar. A new template needs an entry here: the build fails without one.
const groups = {
  'Starters': {
    'aspire-pulumi-empty': 'Empty',
    'aspire-azure-pulumi-starter': 'Container Apps',
    'aspire-appservice-pulumi-starter': 'App Service',
    'aspire-aks-pulumi-starter': 'Kubernetes (AKS)',
  },
  'Data and messaging': {
    'aspire-postgres-pulumi-starter': 'PostgreSQL',
    'aspire-cosmos-pulumi-starter': 'Cosmos DB',
    'aspire-servicebus-pulumi-starter': 'Service Bus',
    'aspire-multistack-pulumi-starter': 'Multi-stack',
    'aspire-private-network-pulumi-starter': 'Private network',
  },
  'API and frontend': {
    'aspire-typespec-pulumi-starter': 'TypeSpec',
    'aspire-react-pulumi-starter': 'React',
  },
  'Sign-in': {
    'aspire-entra-pulumi-starter': 'Entra ID',
    'aspire-typespec-entra-pulumi-starter': 'TypeSpec with Entra ID',
  },
  'AI': {
    'aspire-ai-chat-pulumi-starter': 'AI chat',
  },
};

const read = (path) => readFileSync(path, 'utf8').replace(/^\uFEFF/, '').replace(/\r\n/g, '\n');
const json = (path) => JSON.parse(read(path));
const git = (...args) => execFileSync('git', ['-C', root, ...args], { encoding: 'utf8' });
const yaml = (s) => JSON.stringify(s);
const cell = (s) => String(s).replace(/\|/g, '\\|').replace(/</g, '&lt;');

const templates = readdirSync(join(root, 'templates'), { withFileTypes: true })
  .filter((d) => d.isDirectory() && existsSync(join(root, 'templates', d.name, '.template.config', 'template.json')))
  .map((d) => d.name);
const labels = Object.assign({}, ...Object.values(groups));
const unlisted = templates.filter((t) => !labels[t]);
const gone = Object.keys(labels).filter((t) => !templates.includes(t));
if (unlisted.length || gone.length) {
  throw new Error(`Update "groups" in docs/scripts/sync-templates.mjs. Not listed: ${unlisted.join(', ') || 'none'}. No such template: ${gone.join(', ') || 'none'}.`);
}

// Points a link in a README at the site page of a template, or at GitHub. `dir` is the README's folder.
const rewriteLinks = (markdown, dir) => markdown.replace(/\]\((?!https?:|mailto:|#)([^)\s]+)\)/g, (_, link) => {
  const [path, anchor] = link.split('#');
  const target = new URL(path, `file:///${dir ? `${dir}/` : ''}`).pathname.slice(1).replace(/\/$/, '');
  const template = target.match(/^templates\/([^/]+)(\/README\.md)?$/)?.[1];
  const hash = anchor ? `#${anchor}` : '';
  return template && labels[template] ? `](${BASE}/templates/${template}/${hash})` : `](${REPO}/blob/main/${target}${hash})`;
});

// Summaries come from the list under "## Templates" in the root README.
const summaries = Object.fromEntries(
  [...read(join(root, 'README.md')).matchAll(/^- \[`([^`]+)`\]\(templates\/[^)]+\): (.+)$/gm)]
    .map(([, id, text]) => [id, rewriteLinks(text, '')]),
);

// The history of the templates, newest first. It needs a full clone.
if (git('rev-parse', '--is-shallow-repository').trim() === 'true') {
  throw new Error('The release notes need the whole git history: fetch it with "git fetch --unshallow" (in Actions, fetch-depth: 0).');
}
const commits = git('log', '--first-parent', '--diff-merges=first-parent', '--name-only', '--format=%x01%H%x09%cI%x09%s', 'HEAD', '--', 'templates')
  .split('\x01').filter(Boolean).map((entry) => {
    const [head, ...files] = entry.split('\n');
    const [hash, time, ...subject] = head.split('\t');
    return {
      hash,
      date: new Date(time).toISOString().slice(0, 10),
      subject: subject.join('\t'),
      templates: templates.filter((t) => files.some((f) => f.startsWith(`templates/${t}/`))),
    };
  });

// A commit's title as Markdown, with its pull request linked.
const title = (commit) => {
  const [, text, pull] = commit.subject.match(/^(.*?)(?: \(#(\d+)\))?$/);
  const safe = text.replace(/[\\`*_[\]<>]/g, '\\$&').replace(/@/g, '&#64;');
  return pull ? `${safe} ([#${pull}](${REPO}/pull/${pull}))` : `${safe} ([${commit.hash.slice(0, 7)}](${REPO}/commit/${commit.hash}))`;
};

const options = (dir) => {
  const symbols = json(join(dir, '.template.config', 'template.json')).symbols;
  const host = json(join(dir, '.template.config', 'dotnetcli.host.json')).symbolInfo ?? {};
  return Object.entries(symbols).flatMap(([name, symbol]) => {
    const cli = host[name];
    if (symbol.type !== 'parameter' || !cli?.longName || cli.isHidden || name === 'Framework') return [];
    let values = 'off';
    if (symbol.datatype === 'choice') {
      const choices = symbol.choices.map((c) => c.choice);
      values = [symbol.defaultValue, ...choices.filter((c) => c !== symbol.defaultValue)].map((c) => `\`${c}\``).join(', ');
    }
    return [`| \`--${cli.longName}\` | ${values} | ${cell(symbol.description ?? '')} |`];
  });
};

const packages = (dir) => {
  const appHost = readdirSync(dir).find((d) => d.endsWith('.AppHost'));
  const project = read(join(dir, appHost, `${appHost}.csproj`));
  return [...project.matchAll(/Include="(Sheridan\.[^"]+)" Version="([^"]+)"/g)].map(([, id, version]) => ({ id, version }));
};

rmSync(join(content, 'templates'), { recursive: true, force: true });
mkdirSync(join(content, 'templates'), { recursive: true });

for (const id of templates) {
  const dir = join(root, 'templates', id);
  if (!summaries[id]) throw new Error(`Add ${id} to the list under "## Templates" in the root README.`);
  // The placeholder name that "aspire new" replaces with the app's name.
  const readme = read(join(dir, 'README.md'))
    .replace(/^# .+\n+/, '')
    .replaceAll('Aspire-StarterApplication.1', 'MyApp')
    .replaceAll('Aspire_StarterApplication_1', 'MyApp');
  const rows = options(dir);
  const changes = commits.filter((c) => c.templates.includes(id));
  const page = [
    '---',
    `title: ${yaml(id)}`,
    `description: ${yaml(json(join(dir, '.template.config', 'template.json')).description)}`,
    'sidebar:',
    `  label: ${yaml(labels[id])}`,
    `editUrl: ${REPO}/edit/main/templates/${id}/README.md`,
    '---',
    '',
    `[Source](${REPO}/tree/main/templates/${id}) · [Recent changes](#recent-changes)`,
    '',
    summaries[id],
    '',
    '## Create it',
    '',
    'From the folder that contains your clone of the repository ([how to](' + `${BASE}/get-started/create-an-app/` + ')):',
    '',
    '```shell',
    `dotnet new install ./Sheridan.Templates/templates/${id}`,
    `dotnet new ${id} --name MyApp --output MyApp`,
    '```',
    '',
    ...(rows.length ? ['| Option | Values (default first) | What it does |', '| --- | --- | --- |', ...rows, ''] : []),
    '## Sheridan packages',
    '',
    '| Package | Version |',
    '| --- | --- |',
    ...packages(dir).map((p) => `| [\`${p.id}\`](https://www.nuget.org/packages/${p.id}) | ${p.version} |`),
    '',
    rewriteLinks(readme, `templates/${id}`).trim(),
    '',
    '## Recent changes',
    '',
    ...changes.slice(0, 10).map((c) => `- ${c.date}: ${title(c)}`),
    '',
    `All changes to all templates are in the [release notes](${BASE}/reference/release-notes/).`,
    '',
  ];
  writeFileSync(join(content, 'templates', `${id}.md`), page.join('\n'));
}

const overview = [
  '---',
  'title: All templates',
  'description: What each template creates.',
  '---',
  '',
  ...Object.entries(groups).flatMap(([group, items]) => [
    `## ${group}`,
    '',
    ...Object.entries(items).flatMap(([id, label]) => [`### [${label}](${BASE}/templates/${id}/)`, '', `\`${id}\`: ${summaries[id]}`, '']),
  ]),
];
writeFileSync(join(content, 'templates', 'index.md'), overview.join('\n'));

const notes = [
  '---',
  'title: Release notes',
  'description: What changed in the templates, by date.',
  'editUrl: false',
  'tableOfContents:',
  '  maxHeadingLevel: 2',
  '---',
  '',
  'The templates have no version numbers: `main` is live, so a change reaches new apps as soon as it is merged. Apps you have already created do not change. Pull your clone to get the latest templates.',
  '',
];
for (const date of new Set(commits.map((c) => c.date))) {
  notes.push(`## ${date}`, '');
  for (const c of commits.filter((commit) => commit.date === date)) {
    const names = c.templates.length > 3 ? `${c.templates.length} templates` : c.templates.map((t) => `[${labels[t]}](${BASE}/templates/${t}/)`).join(', ');
    notes.push(`- ${title(c)}${names ? `. _${names}_` : ''}`);
  }
  notes.push('');
}
mkdirSync(join(content, 'reference'), { recursive: true });
writeFileSync(join(content, 'reference', 'release-notes.md'), notes.join('\n'));

const sidebar = [
  { label: 'All templates', slug: 'templates' },
  ...Object.entries(groups).map(([label, items]) => ({ label, items: Object.keys(items).map((id) => ({ slug: `templates/${id}` })) })),
];
writeFileSync(join(root, 'docs', 'templates.generated.json'), `${JSON.stringify(sidebar, null, 2)}\n`);
console.log(`Synced ${templates.length} template pages and ${commits.length} changes.`);
