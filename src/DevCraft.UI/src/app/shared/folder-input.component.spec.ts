import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormsModule } from '@angular/forms';
import { FolderInputComponent } from './folder-input.component';
import { DevCraftBridge } from '../core/models';

@Component({
  imports: [FormsModule, FolderInputComponent],
  template: `<form><dc-folder-input name="folder" placeholder="~/Source" [(ngModel)]="folder" /></form>`,
})
class HostComponent {
  readonly folder = signal('/start');
}

async function render() {
  await TestBed.configureTestingModule({ imports: [HostComponent] }).compileComponents();
  const fixture = TestBed.createComponent(HostComponent);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

function browse(element: HTMLElement): HTMLButtonElement | undefined {
  return Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Browse…');
}

describe('FolderInput', () => {
  afterEach(() => {
    delete window.devcraft;
  });

  it('fills the value from the native folder chooser', async () => {
    const chooseFolder = vi.fn().mockResolvedValue('/Users/someone/Source/repos');
    window.devcraft = { chooseFolder } as unknown as DevCraftBridge;
    const { fixture, element } = await render();

    const input = element.querySelector('input') as HTMLInputElement;
    expect(input.value).toBe('/start');
    expect(input.placeholder).toBe('~/Source');

    browse(element)!.click();
    await settle(fixture);

    expect(chooseFolder).toHaveBeenCalledWith('/start');
    expect(fixture.componentInstance.folder()).toBe('/Users/someone/Source/repos');
    expect(input.value).toBe('/Users/someone/Source/repos');
  });

  it('keeps the value when the chooser is cancelled', async () => {
    window.devcraft = { chooseFolder: vi.fn().mockResolvedValue(null) } as unknown as DevCraftBridge;
    const { fixture, element } = await render();
    browse(element)!.click();
    await settle(fixture);
    expect(fixture.componentInstance.folder()).toBe('/start');
  });

  it('stays typeable', async () => {
    window.devcraft = { chooseFolder: vi.fn() } as unknown as DevCraftBridge;
    const { fixture, element } = await render();
    const input = element.querySelector('input') as HTMLInputElement;
    input.value = '~/typed';
    input.dispatchEvent(new Event('input'));
    await settle(fixture);
    expect(fixture.componentInstance.folder()).toBe('~/typed');
  });

  it('hides Browse without the desktop bridge', async () => {
    const { element } = await render();
    expect(element.querySelector('input')).toBeTruthy();
    expect(browse(element)).toBeUndefined();
  });
});
