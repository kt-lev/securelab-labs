await (async () => {
  const check = (condition, message) => {
    if (!condition) throw new Error(message);
  };
  const samples = [
    `Користувач O'Brien написав "терміново"`,
    "5 < 7 і 9 > 3",
    "Київ — Ω",
    "<b>жирний</b> текст",
    "А".repeat(4000)
  ];
  for (const sample of samples) {
    const created = await fetch("/api/incidents", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ title: "LR5 positive", description: sample, severity: "Low", occurredAtUtc: new Date().toISOString() })
    });
    check(created.status === 201, `POST ${created.status}`);
    const { id } = await created.json();
    const stored = await (await fetch(`/api/incidents/${id}`)).json();
    check(stored.description === sample, "Stored value differs from input");
    document.querySelector("#incident-id").value = id;
    await load();
    const box = document.querySelector("#description");
    check(box.textContent === sample, "Rendered text differs");
    check(box.childElementCount === 0, "Text became HTML elements");
    console.log("ok:", sample.length > 60 ? `${sample.length} символів` : sample);
  }
  console.log("PASS: positive strings stored unchanged and rendered as text");
})();
