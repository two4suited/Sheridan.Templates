// Compiles the TypeSpec files into generated/. The Spec project runs this on every build.
// Builds can overlap (an IDE and a terminal, or two projects built at once), so only one
// process works at a time, and generated/ is replaced only when compiling succeeds.
import { spawn } from "node:child_process";
import { createHash } from "node:crypto";
import * as fs from "node:fs";
import { join, relative, resolve } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";

const root = import.meta.dirname;
const at = (...parts) => join(root, ...parts);
const output = at("generated");
const staging = at(".staging");
const lock = at(".generate.lock");
const ignored = new Set(["node_modules", "generated", ".staging", ".generate.lock", "bin", "obj"]);

const read = (path) => (fs.existsSync(path) ? fs.readFileSync(path, "utf8") : undefined);
const remove = (path) => fs.rmSync(path, { recursive: true, force: true, maxRetries: 5 });

function find(folder, matches) {
  return fs.readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const path = join(folder, entry.name);
    if (entry.isDirectory()) return ignored.has(entry.name) ? [] : find(path, matches);
    return matches(entry.name) ? [path] : [];
  });
}

function hash(paths) {
  const result = createHash("sha256");
  for (const path of paths.sort()) result.update(`${relative(root, path)}\0${read(path)}\0`);
  return result.digest("hex");
}

// The lock is a folder, because creating one fails if it exists. Its owner keeps touching it,
// so one left behind by a stopped build can be told apart and removed.
async function acquireLock() {
  for (;;) {
    try {
      fs.mkdirSync(lock);
      break;
    } catch (error) {
      if (error.code !== "EEXIST") throw error;
      const touched = fs.statSync(lock, { throwIfNoEntry: false })?.mtimeMs;
      if (touched && Date.now() - touched > 30_000) remove(lock);
      else await sleep(250);
    }
  }
  const heartbeat = setInterval(() => fs.utimesSync(lock, new Date(), new Date()), 2_000);
  return () => {
    clearInterval(heartbeat);
    remove(lock);
  };
}

// Runs without blocking, so that the lock keeps being touched.
async function run(command, options = {}) {
  return new Promise((resolve, reject) => {
    const child = spawn(command, { cwd: root, shell: true, ...options });
    let text = "";
    child.stdout?.on("data", (data) => (text += data));
    child.stderr?.on("data", (data) => (text += data));
    child.on("error", reject);
    child.on("close", (code) => resolve({ code, text }));
  });
}

// Writes the compiler's messages in the form that MSBuild and editors list as errors.
function report(text) {
  const plain = text.replace(/\x1b\[[0-9;]*m/g, "");
  console.log(
    plain.replace(
      /^(.+?):(\d+):(\d+) - (error|warning) ([^\s:]+):? /gm,
      (_, file, line, column, kind, code) => `${resolve(root, file)}(${line},${column}): ${kind} ${code}: `,
    ),
  );
}

async function restore() {
  const stamp = at("node_modules", ".restore-stamp");
  const wanted = () => hash([at("package.json"), at("package-lock.json")].filter(fs.existsSync));
  if (read(stamp) === wanted()) return;
  const { code } = await run("npm install --no-audit --no-fund", { stdio: "inherit" });
  if (code !== 0) throw new Error("'npm install' failed.");
  fs.writeFileSync(stamp, wanted());
}

async function generate() {
  const inputs = find(root, (name) => name.endsWith(".tsp"));
  inputs.push(at("tspconfig.yaml"), at("package.json"), at("generate.mjs"));
  const wanted = hash(inputs);
  const stamp = join(output, ".input-hash");
  if (read(stamp) === wanted) return;

  remove(staging);
  const compiler = at("node_modules", "@typespec", "compiler", "cmd", "tsp.js");
  const { code, text } = await run(
    `"${process.execPath}" "${compiler}" compile . --pretty false --output-dir "${staging}"`,
  );
  report(text);
  if (code !== 0) throw new Error("The TypeSpec files did not compile. generated/ was not changed.");

  // Only the C# files are used. The emitters' project and solution files would confuse editors.
  for (const path of find(staging, (name) => /\.(csproj|slnx|targets)$/.test(name))) remove(path);
  remove(join(staging, "client", "tests"));

  fs.writeFileSync(join(staging, ".input-hash"), wanted);
  remove(output);
  fs.renameSync(staging, output);
  console.log("Generated code from the TypeSpec files.");
}

const release = await acquireLock();
try {
  await restore();
  await generate();
} catch (error) {
  console.error(`generate.mjs : error TSP0001: ${error.message}`);
  process.exitCode = 1;
} finally {
  remove(staging);
  release();
}
