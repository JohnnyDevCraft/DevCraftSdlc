import { TestBed } from '@angular/core/testing';
import { LibraryImportModalComponent } from './library-import-modal.component';
import { ApiService } from '../../core/api.service';

const report = {
  source: 'github.com/JohnnyDevCraft/DevCraft.DotNet',
  fromCatalog: true,
  added: 16,
  updated: 0,
  unchanged: 0,
  locallyModified: 1,
  failed: 1,
  kinds: [
    { kind: 'skills', added: 0, updated: 0, unchanged: 0, locallyModified: 0, failed: 0 },
    { kind: 'standards', added: 4, updated: 0, unchanged: 0, locallyModified: 1, failed: 0 },
    { kind: 'architectures', added: 9, updated: 0, unchanged: 0, locallyModified: 0, failed: 1 },
    { kind: 'templates', added: 3, updated: 0, unchanged: 0, locallyModified: 0, failed: 0 },
    { kind: 'governance', added: 0, updated: 0, unchanged: 0, locallyModified: 0, failed: 0 },
  ],
  items: [
    { kind: 'standards', name: 'C# Standards', slug: 'csharp', outcome: 'LocallyModified', reason: 'edited in DevCraft since the last import.' },
    { kind: 'architectures', name: 'Gone', slug: 'gone', outcome: 'Failed', reason: 'file architectures/gone.md not found.' },
  ],
};

async function render() {
  const api = { importLibraryRepo: vi.fn().mockResolvedValue(report) };
  await TestBed.configureTestingModule({
    imports: [LibraryImportModalComponent],
    providers: [{ provide: ApiService, useValue: api }],
  }).compileComponents();
  const fixture = TestBed.createComponent(LibraryImportModalComponent);
  const imported = vi.fn();
  fixture.componentInstance.imported.subscribe(imported);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api, imported };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

function submit(element: HTMLElement) {
  (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
}

describe('LibraryImportModal', () => {
  it('rejects an empty url', async () => {
    const { fixture, element, api } = await render();
    submit(element);
    await settle(fixture);
    expect(api.importLibraryRepo).not.toHaveBeenCalled();
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('GitHub repository URL');
  });

  it('posts the url and shows the report', async () => {
    const { fixture, element, api, imported } = await render();
    const input = element.querySelector('input[name="url"]') as HTMLInputElement;
    input.value = ' https://github.com/JohnnyDevCraft/DevCraft.DotNet.git ';
    input.dispatchEvent(new Event('input'));
    submit(element);
    await settle(fixture);
    expect(api.importLibraryRepo).toHaveBeenCalledWith('https://github.com/JohnnyDevCraft/DevCraft.DotNet.git');
    expect(element.querySelector('tr[data-import-kind="architectures"]')?.textContent).toContain('9');
    expect(element.textContent).toContain('16 added');
    expect(element.textContent).toContain('edited in DevCraft since the last import.');
    expect(element.textContent).toContain('architectures/gone.md');
    expect(imported).toHaveBeenCalledTimes(1);
  });
});
