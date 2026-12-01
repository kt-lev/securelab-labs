await (async () => {
  const check = (condition, message) => {
    if (!condition) throw new Error(message);
  };
  const marker = () => document.querySelector("#lab05-marker-target").getAttribute("data-lab05-marker");
  const id = document.querySelector("#incident-id").value.trim();
  check(id.length > 0, "Enter the fixture Guid");
  check(marker() === null, "Reload before test");
  const response = await fetch(`/api/incidents/${encodeURIComponent(id)}`);
  check(response.status === 200, `Unexpected HTTP ${response.status}`);
  const data = await response.json();
  const comments = data.comments ?? [];
  const fixtures = [data.description, ...comments.map(comment => comment.text)];
  check(fixtures.some(text => text.includes("data-lab05-marker")), "Wrong fixture");
  for (let pass = 1; pass <= 2; pass++) {
    await load();
    const box = document.querySelector("#description");
    check(box.textContent === data.description, `Description text changed (render ${pass})`);
    check(box.childElementCount === 0, `Description became HTML elements (render ${pass})`);
    const paragraphs = document.querySelectorAll("#comments > p");
    check(paragraphs.length === comments.length, `Comments duplicated or lost (render ${pass})`);
    comments.forEach((comment, index) => {
      check(paragraphs[index].textContent === comment.text, `Comment ${index} text changed (render ${pass})`);
      check(paragraphs[index].childElementCount === 0, `Comment ${index} became HTML elements (render ${pass})`);
    });
  }
  await new Promise(resolve => setTimeout(resolve, 500));
  check(marker() === null, "Marker executed");
  console.log(`PASS: description and ${comments.length} comment(s) rendered as plain text, re-render without duplication`);
})();
