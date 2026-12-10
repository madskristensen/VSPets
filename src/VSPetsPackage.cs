global using System;
global using Community.VisualStudio.Toolkit;
global using Microsoft.VisualStudio.Shell;
global using Task = System.Threading.Tasks.Task;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio;
using VSPets.Models;
using VSPets.Options;
using VSPets.Pets;
using VSPets.Services;

namespace VSPets
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [InstalledProductRegistration(Vsix.Name, Vsix.Description, Vsix.Version)]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [Guid(PackageGuids.VSPetsString)]
    [ProvideAutoLoad(VSConstants.UICONTEXT.ShellInitialized_string, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideOptionPage(typeof(OptionsProvider.GeneralOptions), Vsix.Name, "General", 0, 0, true, SupportsProfiles = true)]
    public sealed class VSPetsPackage : ToolkitPackage
    {
        private DTE2 _dte;
        private EnvDTE.BuildEvents _buildEvents;
        private RatingPrompt _ratingPrompt;
        private readonly Random _startupRandom = new();

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await this.RegisterCommandsAsync();

            // Initialize the pet manager after VS is fully loaded
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            try
            {
                // Load settings
                General settings = await General.GetLiveInstanceAsync();
                ApplyBehaviorSettings(settings);
                General.Saved += OnSettingsSaved;

                await PetManager.Instance.InitializeAsync();

                // Rating prompt
                _ratingPrompt = new RatingPrompt("MadsKristensen.VSPets", Vsix.Name, settings, 5);
                PetManager.Instance.PetAdded += OnPetAdded;

                // Subscribe to build events
                _dte = await VS.GetServiceAsync<DTE, DTE2>();
                if (_dte != null)
                {
                    _buildEvents = _dte.Events.BuildEvents;
                    _buildEvents.OnBuildDone += OnBuildDone;
                }

                // Try to restore saved pets if enabled
                if (settings.RememberPets)
                {
                    List<PetData> savedPets = await PetPersistenceService.LoadPetsAsync();
                    if (savedPets.Any())
                    {
                        // Stagger pet spawns to avoid overlap
                        foreach (PetData petData in savedPets)
                        {
                            await PetManager.Instance.AddPetAsync(petData.PetType, petData.Color, petData.Name, petData.Size);

                            // Wait before spawning next pet (except for the last one)
                            if (petData != savedPets.Last())
                            {
                                // Randomize spacing between pets to feel natural
                                var spawnDelay = _startupRandom.Next(4000, 10001); // 4-10 seconds
                                await Task.Delay(spawnDelay, cancellationToken);
                            }
                        }
                    }
                    else if (settings.AutoSpawnOnStartup && PetManager.Instance.PetCount == 0)
                    {
                        // No saved pets, spawn a default one if enabled
                        await PetManager.Instance.AddRandomPetAsync();
                    }
                }
                else if (settings.AutoSpawnOnStartup && PetManager.Instance.PetCount == 0)
                {
                    // Persistence disabled but auto-spawn enabled
                    await PetManager.Instance.AddRandomPetAsync();
                }
            }
            catch (Exception ex)
            {
                await ex.LogAsync();
            }
        }

        private void OnBuildDone(vsBuildScope scope, vsBuildAction action)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            // Use VS-reported final build result. LastBuildInfo is number of failed projects (0 = success).
            var buildSuccess = _dte?.Solution?.SolutionBuild?.LastBuildInfo == 0;
            PetManager.Instance.NotifyBuildComplete(buildSuccess);
        }

        private void OnPetAdded(object sender, PetEventArgs e)
        {
            _ratingPrompt?.RegisterSuccessfulUsage();
        }

        private static void OnSettingsSaved(General settings)
        {
            ApplyBehaviorSettings(settings);
        }

        private static void ApplyBehaviorSettings(General settings)
        {
            PetBehaviorSettings.EnableIdleAnimations = settings.EnableIdleAnimations;
            PetBehaviorSettings.EnableRandomBehaviors = settings.EnableRandomBehaviors;
        }

        protected override void Dispose(bool disposing)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (disposing)
            {
                // Unsubscribe from events
                if (_buildEvents != null)
                {
                    _buildEvents.OnBuildDone -= OnBuildDone;
                }

                PetManager.Instance.PetAdded -= OnPetAdded;
                General.Saved -= OnSettingsSaved;

                // Save pets before closing - must complete synchronously to avoid data loss
                try
                {
                    General settings = General.Instance;
                    if (settings.RememberPets)
                    {
                        IReadOnlyList<IPet> pets = PetManager.Instance.GetPets();
                        var petDataList = pets.Select(p => new PetData
                        {
                            Name = p.Name,
                            PetType = p.PetType,
                            Color = p.Color,
                            Size = p.Size
                        }).ToList();

                        // Use synchronous save with timeout to ensure data is persisted before VS exits
                        var saveCompleted = JoinableTaskFactory.Run(async () =>
                        {
                            Task saveTask = PetPersistenceService.SavePetsAsync(petDataList);
                            Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(3));
                            Task completedTask = await Task.WhenAny(saveTask, timeoutTask);

                            if (completedTask != saveTask)
                            {
                                return false;
                            }

                            await saveTask;
                            return true;
                        });

                        if (!saveCompleted)
                        {
                            new TimeoutException("Timed out while saving pet state during package disposal.").Log();
                        }
                    }
                }
                catch (Exception ex)
                {
                    ex.Log();
                }

                PetManager.Instance.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}