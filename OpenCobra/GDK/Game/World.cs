// World
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using DryIoc;
using OpenCobra.GDK.Streaming;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace OpenCobra.GDK.Game;

public abstract class World : IWorld {
  private readonly ObservableCollection<ISystem> systems = [];
  private bool disposed;

  protected WeakReference<IWorld> WeakReference => new(this);
  public Progress Progress { get; protected set; } = Progress.COMPLETE;
  public IReadOnlyCollection<ISystem> Systems => systems.AsReadOnly();

  protected World() {
    systems.CollectionChanged += SystemsChanged;

    // Provide the current load progress to systems
    IGame.IoC.Register<Progress>(
      Reuse.Singleton,
      Made.Of(() => Progress),
      Setup.With(weaklyReferenced: true, preventDisposal: true)
    );
  }

  public abstract void Load();

  /// <summary>
  /// Registers <paramref name="system"/> so it is scheduled on every world update.
  /// </summary>
  public void AddSystem(ISystem system) => systems.Add(system);

  /// <summary>
  /// Unregisters a previously added system.
  /// </summary>
  /// <returns>Whether the system was registered.</returns>
  public bool RemoveSystem(ISystem system) => systems.Remove(system);

  protected virtual void Dispose(bool disposing) {
    if (disposed) return;
    if (disposing) {
      // Shutdown all systems
      foreach (var system in systems) {
        system.Stop();
        system.Dispose();
      }
      systems.Clear();
    }
    disposed = true;
  }

  public void Dispose() {
    // Do not change this code! Put cleanup code in 'Dispose(bool disposing)' method
    Dispose(disposing: true);
    GC.SuppressFinalize(this);
  }

  private void SystemsChanged(object? sender, NotifyCollectionChangedEventArgs e) {
    switch (e.Action) {
      case NotifyCollectionChangedAction.Add:
        foreach (var system in e.NewItems!.Cast<ISystem>()) system.Attach(WeakReference);
        break;
      case NotifyCollectionChangedAction.Remove:
        foreach (var system in e.OldItems!.Cast<ISystem>()) system.Stop();
        break;
      case NotifyCollectionChangedAction.Replace:
        foreach (var system in e.NewItems!.Cast<ISystem>()) system.Attach(WeakReference);
        foreach (var system in e.OldItems!.Cast<ISystem>()) system.Stop();
        break;
      // A reset carries no items to attach or stop; the collection is already cleared.
      case NotifyCollectionChangedAction.Reset:
        break;
      default: return;
    }
  }
}
